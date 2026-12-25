using System.Text.Json;
using System.Text.RegularExpressions;
using UsageCore.Config;
using UsageCore.Model;

namespace UsageCore.Parsing;

public sealed class ParseOptions
{
    /// <summary>Claude Code: the projects directory. Codex: CODEX_HOME. Antigravity: ~/.gemini.</summary>
    public string? Root { get; init; }
    public PricingConfig? Pricing { get; init; }
    public Settings? Settings { get; init; }

    /// <summary>Injectable so a test never has to write the user's own config.</summary>
    public ProjectConfig? ProjectConfig { get; init; }

    /// <summary>
    /// Where what each file said is kept between parses (<see cref="TranscriptCache"/>);
    /// null reads every file. Codex does not use it.
    /// </summary>
    public string? CacheFile { get; init; }

    /// <summary>The clock, for "today" and the future-timestamp guard.</summary>
    public Func<DateTimeOffset>? Now { get; init; }
}

/// <summary>
/// Claude Code's transcripts: one JSONL file per session under
/// <c>~/.claude/projects/&lt;encoded-cwd&gt;/</c>, usage on <c>type: "assistant"</c>
/// lines under <c>message.usage</c>.
/// </summary>
/// <remarks>
/// <para><b>Trap 1 - the same message is written many times.</b> Streaming
/// partials (one line per update, same message id and request id) and session
/// replay (resuming copies earlier history into the new file, sometimes in a
/// different project). Counting every line inflates cost by ~89%. De-duplicate
/// GLOBALLY on (message.id, requestId).</para>
/// <para><b>Trap 2 - output_tokens placeholders are recoverable.</b> Early
/// partials carry 1-4; the final line carries the truth. Keep the MAXIMUM per
/// key.</para>
/// <para><b>Trap 3 - subagent transcripts are nested</b> under
/// <c>&lt;session&gt;/subagents/agent-*.jsonl</c>. Recurse.</para>
/// <para><b>Trap 4 - cache writes are split by TTL</b> and priced differently.
/// Prefer <c>cache_creation.ephemeral_5m/1h</c>; the flat legacy field is 5m.</para>
/// </remarks>
public static partial class ClaudeParser
{
    private sealed record DiscoveredFile(
        string Abs,
        string Rel,
        string SourceProjectId,
        string SessionId,
        bool IsSubagent,
        string? ParentSessionId)
    {
        /// <summary>After merge rules: a renamed directory carries its target's id.</summary>
        public string ProjectId { get; set; } = SourceProjectId;
    }

    /// <summary>
    /// One line's five buckets. A class, and not the wider TokenCounts, because
    /// most lines carry no usage: inline, every one of them paid for it.
    /// </summary>
    private sealed record LineTokens(long Input, long Output, long CacheRead, long CacheWrite5m, long CacheWrite1h)
    {
        public TokenCounts Counts => new(Input, Output, CacheRead, CacheWrite5m, CacheWrite1h);
    }

    /// <summary>Held once per line until the parse ends, so it is kept small.</summary>
    private readonly record struct LineRecord(long? TimestampMs, string? LineModel, string? Key, LineTokens? Tokens);

    private sealed class FileRecords(DiscoveredFile file)
    {
        public DiscoveredFile File { get; } = file;
        public List<LineRecord> Records { get; } = [];
        public long? FirstTimestampMs { get; set; }
        public string? FirstCwd { get; set; }
        public Dictionary<string, int> CwdCounts { get; } = new(StringComparer.Ordinal);
        public FileDiagnostics Diag { get; } = new();
    }

    /// <summary>
    /// Re-encodes a working directory the way Claude Code names project
    /// directories: every character outside [A-Za-z0-9] becomes a dash. Lossy
    /// (<c>My App</c> and <c>My_App</c> collide) so it cannot be reversed - but it
    /// can be applied forwards to ask which path a directory is named after.
    /// </summary>
    /// <summary>Claude Code's placeholder model for a turn that made no API call. Never counted.</summary>
    public const string SyntheticModel = "<synthetic>";

    public static string EncodeProjectDir(string cwd) => NonAlphanumeric().Replace(cwd, "-");

    [GeneratedRegex("[^A-Za-z0-9]")]
    private static partial Regex NonAlphanumeric();

    public static UsageReport Parse(ParseOptions? options = null)
    {
        options ??= new ParseOptions();
        var projectsDir = options.Root ?? AppPaths.ClaudeProjectsDir;
        var pricing = options.Pricing ?? ModelSettings.LoadEffectivePricing(ProviderId.Claude);
        var settings = options.Settings ?? AppConfig.LoadSettings();
        var projectConfig = options.ProjectConfig ?? ProjectSettings.LoadEffective(ProviderId.Claude);
        var nowMs = (options.Now?.Invoke() ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds();

        var diagnostics = new ParseDiagnostics();
        var files = Discover(projectsDir, diagnostics.Warnings);
        diagnostics.FilesScanned = files.Count;

        // Merge rules first, so a renamed directory lands in its target's buckets.
        foreach (var file in files)
        {
            file.ProjectId = AppConfig.ResolveProjectId(file.SourceProjectId, projectConfig.Merge, diagnostics.Warnings);
        }

        // Read every file once, in parallel; merge per-file counters in file order.
        // An unchanged file comes from the cache instead of being read.
        var pool = new StringPool();
        var fileRecords = TranscriptCache.ReadAll(
            options.CacheFile,
            [.. files.Select(f => f.Abs)],
            FileStamp.Of,
            (i, buffer) => ReadFile(files[i], nowMs, pool, buffer),
            fr => fr.Diag.Repeatable,
            WriteRecords,
            (r, i) => ReadRecords(r, files[i]));
        foreach (var fr in fileRecords) fr.Diag.MergeInto(diagnostics);

        // Trap 1 + 2: one canonical token set per key, the largest output wins.
        var canonical = new Dictionary<string, LineTokens>(StringComparer.Ordinal);
        var firstSeenOutput = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var fr in fileRecords)
        {
            foreach (var record in fr.Records)
            {
                if (record.Key is null || record.Tokens is not { } tokens) continue;
                if (!canonical.TryGetValue(record.Key, out var existing))
                {
                    canonical[record.Key] = tokens;
                    firstSeenOutput[record.Key] = tokens.Output;
                }
                else if (tokens.Output > existing.Output)
                {
                    canonical[record.Key] = tokens;
                }
            }
        }
        foreach (var (key, tokens) in canonical)
        {
            if (firstSeenOutput[key] < tokens.Output) diagnostics.OutputTokensRecovered++;
        }

        // Chronological, so a replayed message is credited to its ORIGINAL session.
        var ordered = fileRecords
            .Select((fr, index) => (fr, index))
            .OrderBy(x => x.fr.FirstTimestampMs ?? long.MaxValue)
            .ThenBy(x => x.index)
            .Select(x => x.fr)
            .ToList();

        var acc = new Accumulator(tracksReasoning: false);
        var projectCwd = new Dictionary<string, string>(StringComparer.Ordinal);
        var projectCwdFallback = new Dictionary<string, string>(StringComparer.Ordinal);
        var dirCwdCounts = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        var mergedFrom = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var sessions = new List<SessionSummary>();
        var unpriced = new SortedSet<string>(StringComparer.Ordinal);
        var counted = new HashSet<string>(StringComparer.Ordinal);
        var maxIdleGapSeconds = settings.MaxIdleGapMinutes * 60;

        foreach (var fr in ordered)
        {
            var file = fr.File;
            // A merged project shows the surviving directory's path; a merged-in
            // path is only a fallback.
            if (fr.FirstCwd is { } firstCwd)
            {
                if (file.SourceProjectId == file.ProjectId) projectCwd.TryAdd(file.ProjectId, firstCwd);
                else projectCwdFallback.TryAdd(file.ProjectId, firstCwd);
            }
            // Counted against the directory the file actually lives in: a
            // replayed conversation names another project's path.
            if (!dirCwdCounts.TryGetValue(file.SourceProjectId, out var dirCounts))
            {
                dirCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                dirCwdCounts[file.SourceProjectId] = dirCounts;
            }
            foreach (var (seen, count) in fr.CwdCounts)
            {
                dirCounts[seen] = dirCounts.GetValueOrDefault(seen) + count;
            }
            if (file.SourceProjectId != file.ProjectId)
            {
                if (!mergedFrom.TryGetValue(file.ProjectId, out var set))
                {
                    set = new SortedSet<string>(StringComparer.Ordinal);
                    mergedFrom[file.ProjectId] = set;
                }
                set.Add(file.SourceProjectId);
            }
            acc.Project(file.ProjectId);

            string? currentModel = null;
            long? lastKeptMs = null;
            double sessionRuntime = 0;
            long sessionMessages = 0, sessionTokens = 0;
            double sessionCost = 0;
            var sessionSuspicious = 0;
            long? firstTs = null, lastTs = null, minMs = null, maxMs = null;
            var sessionModels = new List<string>();

            foreach (var record in fr.Records)
            {
                // Already counted: a replay or a streaming partial. It adds
                // neither tokens nor runtime.
                if (record.Key is not null)
                {
                    if (!counted.Add(record.Key))
                    {
                        diagnostics.DuplicateLinesSkipped++;
                        continue;
                    }
                }

                // Claude Code's placeholder for a turn that made no API call. No
                // tokens, no cost and not a model anyone chose: not counted as a
                // message, and not a model taking over - the time around it stays
                // with whoever was working.
                var synthetic = record.LineModel == SyntheticModel;
                if (record.LineModel is not null && !synthetic) currentModel = record.LineModel;

                if (record.TimestampMs is { } ts)
                {
                    firstTs ??= ts;
                    lastTs = ts;
                    minMs = minMs is null ? ts : Math.Min(minMs.Value, ts);
                    maxMs = maxMs is null ? ts : Math.Max(maxMs.Value, ts);

                    // Runtime: gaps between consecutive kept lines, idle excluded.
                    if (lastKeptMs is { } previous && currentModel is not null)
                    {
                        var gap = (ts - previous) / 1000d;
                        if (gap > 0 && gap <= maxIdleGapSeconds)
                        {
                            sessionRuntime += gap;
                            acc.AddRuntime(file.ProjectId, Dates.LocalDate(ts, settings.LocalUtcOffsetHours), currentModel, gap, Dates.LocalHour(ts, settings.LocalUtcOffsetHours));
                        }
                    }
                    lastKeptMs = ts;
                }

                if (record.Key is null || record.Tokens is null || synthetic) continue;
                var tokens = canonical.GetValueOrDefault(record.Key, record.Tokens).Counts;
                var model = record.LineModel ?? currentModel ?? "(unknown)";
                if (!sessionModels.Contains(model)) sessionModels.Add(model);

                var date = record.TimestampMs is { } t ? Dates.LocalDate(t, settings.LocalUtcOffsetHours) : Dates.UnknownDate;
                var rate = AppConfig.GetRate(pricing, model, date);
                if (rate is null) unpriced.Add(model);
                var cost = AppConfig.CostOf(tokens, rate);
                if (record.TimestampMs is { } t2 && Dates.LocalHour(t2, settings.LocalUtcOffsetHours) is { } hour)
                {
                    acc.AddHour(file.ProjectId, hour);
                }

                acc.AddMessage(file.ProjectId, date, model, tokens, cost, rate is null);

                sessionMessages++;
                sessionTokens += tokens.Total;
                sessionCost += cost;

                // Known Claude Code limitation: output_tokens occasionally stays a
                // placeholder. Anything still tiny despite a large context is
                // flagged, not trusted. Measured to be immaterial, so the UI does
                // not surface it; the counter is how a change would be noticed.
                if (tokens.Output < settings.SuspiciousOutputTokens
                    && tokens.Input + tokens.CacheRead >= settings.SuspiciousContextTokens)
                {
                    sessionSuspicious++;
                }
            }

            sessions.Add(new SessionSummary
            {
                SessionId = file.SessionId,
                ProjectId = file.ProjectId,
                File = file.Rel,
                FirstTimestampMs = firstTs,
                LastTimestampMs = lastTs,
                RuntimeSeconds = sessionRuntime,
                SpanSeconds = minMs is { } lo && maxMs is { } hi ? (hi - lo) / 1000d : 0,
                Models = sessionModels,
                Messages = sessionMessages,
                TotalTokens = sessionTokens,
                CostUsd = sessionCost,
                IsSubagent = file.IsSubagent,
                ParentSessionId = file.ParentSessionId,
                PossiblyInaccurateOutput = sessionSuspicious > 0,
                SuspiciousMessageCount = sessionSuspicious,
            });
        }

        diagnostics.UniqueMessages = counted.Count;
        diagnostics.UnpricedModels = [.. unpriced];

        var projects = acc.Projects.Select(kv =>
        {
            var id = kv.Key;
            var mergedIn = mergedFrom.TryGetValue(id, out var m) ? m.ToList() : [];
            var cwd = PickProjectCwd(id, dirCwdCounts.GetValueOrDefault(id))
                      ?? mergedIn.Select(source => PickProjectCwd(source, dirCwdCounts.GetValueOrDefault(source))).FirstOrDefault(p => p is not null)
                      ?? projectCwd.GetValueOrDefault(id)
                      ?? projectCwdFallback.GetValueOrDefault(id);
            return new ProjectSummary
            {
                Id = id,
                Cwd = cwd,
                Name = projectConfig.DisplayNames.TryGetValue(id, out var display) ? display : ReportShaping.DerivedName(id, cwd),
                MergedFrom = mergedIn,
                PerModel = kv.Value.Totals.SortedPerModel(),
                Combined = kv.Value.Totals.Combined,
                Daily = kv.Value.Daily.ToList(),
                Sessions = sessions.Where(s => s.ProjectId == id).OrderByDescending(s => s.CostUsd).ToList(),
            };
        }).ToList();

        return ReportShaping.Finish(ProviderId.Claude, projectsDir, settings, pricing, diagnostics, acc, projects, sessions, nowMs);
    }

    /// <summary>
    /// The path a project directory is named after. Resuming a session from
    /// another directory replays the old conversation - with the OLD cwd - into
    /// the new project's file, so the first cwd seen is not it. Only paths that
    /// re-encode to the directory's own name qualify; ties (the lossy case) go
    /// to the spelling on the most lines.
    /// </summary>
    private static string? PickProjectCwd(string id, Dictionary<string, int>? counts)
    {
        if (counts is null) return null;
        string? best = null;
        var bestCount = -1;
        foreach (var (cwd, count) in counts)
        {
            if (EncodeProjectDir(cwd) != id) continue;
            if (count > bestCount)
            {
                best = cwd;
                bestCount = count;
            }
        }
        return best;
    }

    /// <summary>
    /// Every .jsonl under each project directory, recursively - subagent
    /// transcripts are nested a level down and a flat scan silently drops them.
    /// </summary>
    private static List<DiscoveredFile> Discover(string projectsDir, List<string> warnings)
    {
        var result = new List<DiscoveredFile>();
        string[] projectDirs;
        try
        {
            projectDirs = Directory.GetDirectories(projectsDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            warnings.Add($"Cannot read projects directory {projectsDir}: {ex.Message}");
            return result;
        }

        foreach (var projectDir in projectDirs.Order(StringComparer.Ordinal))
        {
            var projectId = Path.GetFileName(projectDir);
            Walk(projectDir);

            void Walk(string dir)
            {
                string[] entries;
                string[] subdirs;
                try
                {
                    entries = Directory.GetFiles(dir);
                    subdirs = Directory.GetDirectories(dir);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    warnings.Add($"Skipped unreadable directory {dir}: {ex.Message}");
                    return;
                }
                foreach (var file in entries.Order(StringComparer.Ordinal))
                {
                    if (!file.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)) continue;
                    var rel = Path.GetRelativePath(projectsDir, file).Replace('\\', '/');
                    var parts = rel.Split('/');
                    var at = Array.LastIndexOf(parts, "subagents");
                    result.Add(new DiscoveredFile(
                        file,
                        rel,
                        projectId,
                        Path.GetFileNameWithoutExtension(file),
                        rel.Contains("/subagents/", StringComparison.Ordinal),
                        at > 0 ? parts[at - 1] : null));
                }
                foreach (var sub in subdirs.Order(StringComparer.Ordinal)) Walk(sub);
            }
        }
        return result;
    }

    /// <summary>The fields one line contributes. Everything else on it is skipped unread.</summary>
    private struct Line
    {
        public string? Type, Timestamp, Cwd, RequestId, MessageId, Model;
        public bool HasMessage, HasUsage;
        public long Input, Output, CacheRead, FlatCacheWrite, Write5m, Write1h;
        public bool HasCacheCreation;
    }

    private static FileRecords ReadFile(DiscoveredFile file, long nowMs, StringPool pool, LineBuffer buffer)
    {
        var fr = new FileRecords(file);
        try
        {
            using var reader = ByteLineReader.Open(file.Abs, buffer);
            while (reader.TryReadLine(out var bytes))
            {
                if (bytes.IsEmpty) continue;
                fr.Diag.LinesRead++;

                Line line;
                try
                {
                    // Truncated or malformed: skipped, never fatal. Valid JSON
                    // that is not an object (null, a number, an array) is just
                    // as unusable.
                    if (!TryScan(bytes, out line))
                    {
                        fr.Diag.LinesUnparseable++;
                        continue;
                    }
                }
                catch (JsonException)
                {
                    fr.Diag.LinesUnparseable++;
                    continue;
                }

                var ts = Guards.ParseTimestampMs(line.Timestamp, nowMs);
                if (ts is null && line.Timestamp is not null) fr.Diag.ImplausibleTimestamps++;
                if (ts is { } t && (fr.FirstTimestampMs is null || t < fr.FirstTimestampMs)) fr.FirstTimestampMs = t;

                if (line.Cwd is { } cwd)
                {
                    cwd = pool.Get(cwd);
                    fr.FirstCwd ??= cwd;
                    fr.CwdCounts[cwd] = fr.CwdCounts.GetValueOrDefault(cwd) + 1;
                }

                string? key = null;
                LineTokens? tokens = null;
                if (line.HasMessage && line.Type == "assistant")
                {
                    fr.Diag.AssistantLines++;
                    if (line.HasUsage)
                    {
                        // Trap 4: prefer the TTL split; the flat legacy field is the 5m rate.
                        tokens = new LineTokens(
                            Input: line.Input,
                            Output: line.Output,
                            CacheRead: line.CacheRead,
                            CacheWrite5m: line.HasCacheCreation ? line.Write5m : line.FlatCacheWrite,
                            CacheWrite1h: line.HasCacheCreation ? line.Write1h : 0);
                        if (line.MessageId is not null) key = $"{line.MessageId}::{line.RequestId}";
                    }
                }

                fr.Records.Add(new LineRecord(ts, line.Model is null ? null : pool.Get(line.Model), key, tokens));
            }
            fr.Records.TrimExcess();
            fr.Diag.CountOversized(reader, file.Rel);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            fr.Diag.FilesFailed++;
            fr.Diag.Warnings.Add($"Error reading {file.Rel}: {ex.Message}");
        }
        return fr;
    }

    /// <summary>Everything <see cref="ReadFile"/> found, for the cache. <see cref="ReadRecords"/> is its mirror.</summary>
    private static void WriteRecords(CacheWriter w, FileRecords fr)
    {
        fr.Diag.Write(w);
        w.Optional(fr.FirstTimestampMs);
        w.Shared(fr.FirstCwd);
        w.Write(fr.CwdCounts.Count);
        foreach (var (cwd, count) in fr.CwdCounts)
        {
            w.Shared(cwd);
            w.Write(count);
        }
        w.Write(fr.Records.Count);
        long previous = 0;
        foreach (var record in fr.Records)
        {
            w.Write((byte)((record.TimestampMs is null ? 0 : 1) | (record.Tokens is null ? 0 : 2)));
            if (record.TimestampMs is { } ts)
            {
                // As the step from the line before: a byte or two instead of eight.
                w.Write7BitEncodedInt64(ts - previous);
                previous = ts;
            }
            w.Shared(record.LineModel);
            w.Shared(record.Key);
            if (record.Tokens is not { } t) continue;
            w.Write7BitEncodedInt64(t.Input);
            w.Write7BitEncodedInt64(t.Output);
            w.Write7BitEncodedInt64(t.CacheRead);
            w.Write7BitEncodedInt64(t.CacheWrite5m);
            w.Write7BitEncodedInt64(t.CacheWrite1h);
        }
    }

    private static FileRecords ReadRecords(CacheReader r, DiscoveredFile file)
    {
        var fr = new FileRecords(file);
        fr.Diag.Read(r);
        fr.FirstTimestampMs = r.Optional();
        fr.FirstCwd = r.Shared();
        for (var n = r.ReadInt32(); n > 0; n--)
        {
            var cwd = r.Shared()!;
            fr.CwdCounts[cwd] = r.ReadInt32();
        }
        var count = r.ReadInt32();
        fr.Records.Capacity = count;
        long previous = 0;
        for (var n = 0; n < count; n++)
        {
            var has = r.ReadByte();
            long? ts = (has & 1) != 0 ? previous += r.Read7BitEncodedInt64() : null;
            var model = r.Shared();
            var key = r.Shared();
            var tokens = (has & 2) != 0
                ? new LineTokens(
                    Input: r.Read7BitEncodedInt64(),
                    Output: r.Read7BitEncodedInt64(),
                    CacheRead: r.Read7BitEncodedInt64(),
                    CacheWrite5m: r.Read7BitEncodedInt64(),
                    CacheWrite1h: r.Read7BitEncodedInt64())
                : null;
            fr.Records.Add(new LineRecord(ts, model, key, tokens));
        }
        return fr;
    }

    /// <summary>Reads the fields a Claude Code line carries; false when the root is not an object.</summary>
    private static bool TryScan(ReadOnlySpan<byte> bytes, out Line line)
    {
        line = default;
        var r = new Utf8JsonReader(bytes);
        if (!r.Read()) throw new JsonException("Empty line.");
        if (r.TokenType != JsonTokenType.StartObject)
        {
            r.Skip();
            Json.End(ref r);
            return false;
        }

        while (Json.NextProperty(ref r))
        {
            if (r.ValueTextEquals("type"u8)) line.Type = Json.String(ref r);
            else if (r.ValueTextEquals("timestamp"u8)) line.Timestamp = Json.String(ref r);
            else if (r.ValueTextEquals("cwd"u8)) line.Cwd = Json.String(ref r);
            else if (r.ValueTextEquals("requestId"u8)) line.RequestId = Json.String(ref r);
            else if (r.ValueTextEquals("message"u8))
            {
                if (!Json.EnterObject(ref r)) continue;
                line.HasMessage = true;
                while (Json.NextProperty(ref r))
                {
                    if (r.ValueTextEquals("id"u8)) line.MessageId = Json.String(ref r);
                    else if (r.ValueTextEquals("model"u8)) line.Model = Json.String(ref r);
                    else if (r.ValueTextEquals("usage"u8))
                    {
                        if (!Json.EnterObject(ref r)) continue;
                        line.HasUsage = true;
                        ScanUsage(ref r, ref line);
                    }
                    else Json.SkipValue(ref r);
                }
            }
            else Json.SkipValue(ref r);
        }
        Json.End(ref r);
        return true;
    }

    private static void ScanUsage(ref Utf8JsonReader r, ref Line line)
    {
        while (Json.NextProperty(ref r))
        {
            if (r.ValueTextEquals("input_tokens"u8)) line.Input = Json.Count(ref r);
            else if (r.ValueTextEquals("output_tokens"u8)) line.Output = Json.Count(ref r);
            else if (r.ValueTextEquals("cache_read_input_tokens"u8)) line.CacheRead = Json.Count(ref r);
            else if (r.ValueTextEquals("cache_creation_input_tokens"u8)) line.FlatCacheWrite = Json.Count(ref r);
            else if (r.ValueTextEquals("cache_creation"u8))
            {
                if (!Json.EnterObject(ref r)) continue;
                line.HasCacheCreation = true;
                while (Json.NextProperty(ref r))
                {
                    if (r.ValueTextEquals("ephemeral_5m_input_tokens"u8)) line.Write5m = Json.Count(ref r);
                    else if (r.ValueTextEquals("ephemeral_1h_input_tokens"u8)) line.Write1h = Json.Count(ref r);
                    else Json.SkipValue(ref r);
                }
            }
            else Json.SkipValue(ref r);
        }
    }
}

/// <summary>
/// One copy of each repeated string (models, working directories) per parse,
/// rather than one per line.
/// </summary>
internal sealed class StringPool
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _strings = new(StringComparer.Ordinal);

    public string Get(string value) => _strings.GetOrAdd(value, value);
}

/// <summary>Counters one file contributes, merged into the report in file order.</summary>
internal sealed class FileDiagnostics
{
    public long LinesRead;
    public long LinesUnparseable;
    public long AssistantLines;
    public long ImplausibleTimestamps;
    public int FilesFailed;
    public List<string> Warnings { get; } = [];

    /// <summary>Lines past the reader's ceiling are unparseable lines, and worth a warning.</summary>
    public void CountOversized(ByteLineReader reader, string file)
    {
        if (reader.OversizedLines == 0) return;
        LinesRead += reader.OversizedLines;
        LinesUnparseable += reader.OversizedLines;
        Warnings.Add($"Skipped {reader.OversizedLines} line{(reader.OversizedLines == 1 ? "" : "s")} over {ByteLineReader.MaxLineBytes / (1024 * 1024)} MB in {file}.");
    }

    /// <summary>
    /// Whether reading the file again would say the same: not after a failure or
    /// a warning, nor with a timestamp that is only implausible for now.
    /// </summary>
    public bool Repeatable => FilesFailed == 0 && ImplausibleTimestamps == 0 && Warnings.Count == 0;

    /// <summary>The counters a <see cref="Repeatable"/> file can have.</summary>
    public void Write(CacheWriter w)
    {
        w.Write(LinesRead);
        w.Write(LinesUnparseable);
        w.Write(AssistantLines);
    }

    public void Read(CacheReader r)
    {
        LinesRead = r.ReadInt64();
        LinesUnparseable = r.ReadInt64();
        AssistantLines = r.ReadInt64();
    }

    public void MergeInto(ParseDiagnostics d)
    {
        d.LinesRead += LinesRead;
        d.LinesUnparseable += LinesUnparseable;
        d.AssistantLines += AssistantLines;
        d.ImplausibleTimestamps += ImplausibleTimestamps;
        d.FilesFailed += FilesFailed;
        d.Warnings.AddRange(Warnings);
    }
}
