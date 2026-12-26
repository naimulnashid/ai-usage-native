using System.Text.Json;
using System.Text.RegularExpressions;
using UsageCore.Config;
using UsageCore.Model;

namespace UsageCore.Parsing;

/// <summary>
/// Codex rollouts: one JSONL file per thread under
/// <c>$CODEX_HOME/sessions/YYYY/MM/DD/rollout-&lt;local-time&gt;-&lt;thread-id&gt;.jsonl</c>.
/// Nothing about Claude Code's format transfers; the traps are all different.
/// </summary>
/// <remarks>
/// <para><b>Trap 1 - usage is CUMULATIVE, and a reading gets repeated.</b>
/// <c>total_token_usage</c> is authoritative; per-turn usage is its delta, so a
/// repeat contributes zero. Summing <c>last_token_usage</c> overcounts. It is
/// still read, as an independent check (<c>ReconcileFailures</c>).</para>
/// <para><b>Trap 2 - input_tokens already INCLUDES cached tokens.</b> Input
/// carries the uncached remainder only; cache hits are ~98% of the prompt, so
/// pricing both would nearly double the input bill.</para>
/// <para><b>Trap 3 - reasoning_output_tokens is INSIDE output_tokens.</b>
/// Carried for display, never summed or priced.</para>
/// <para><b>Trap 4 - auto-review threads are separate files and real spend.</b>
/// Counted, as their own model band (<c>codex-auto-review</c>, priced by alias).</para>
/// <para><b>Trap 5 - the model is a state, not a per-event field.</b> It comes
/// from the most recent <c>turn_context</c>, written only when it changes. A
/// compacted auto-review thread opens with a <c>token_count</c> before any
/// <c>turn_context</c>, carrying the running total of windows the file no
/// longer holds; those readings take the file's first model.</para>
/// <para><b>A session left alone for a week is compressed</b>, to the same
/// name plus <c>.zst</c>, and unpacked again when it is resumed (Codex's own
/// <c>rollout/src/compression.rs</c>, checked 2026-12-26). The two are one
/// session: where both exist the plain file is the live one.</para>
/// The filename carries LOCAL time while every timestamp inside is UTC.
/// </remarks>
public static partial class CodexParser
{
    private sealed record DiscoveredFile(string Abs, string Rel, string SessionId);

    private readonly record struct RawTotals(long Input, long Cached, long CacheWrite, long Output, long Reasoning, long Total);

    /// <param name="PromptTokens">
    /// This request's prompt, cached part included - what OpenAI's long-context
    /// tier is decided on. From <c>last_token_usage</c>, the turn on its own, never
    /// the delta: a compacted file's first delta is a running total carried over
    /// from earlier windows (Trap 5), tens of millions of tokens no prompt held.
    /// </param>
    private readonly record struct UsageEvent(long? TimestampMs, string Model, string? Cwd, TokenCounts Tokens, long PromptTokens);

    private readonly record struct Tick(long TimestampMs, string? Model, string? Cwd);

    private sealed class FileRecords(DiscoveredFile file)
    {
        public DiscoveredFile File { get; } = file;
        public List<UsageEvent> Events { get; } = [];
        public List<Tick> Ticks { get; } = [];
        public long? FirstTimestampMs { get; set; }
        public long? LastTimestampMs { get; set; }
        public string? Cwd { get; set; }
        public bool IsSubagent { get; set; }
        public string? ParentThreadId { get; set; }
        public string? SubagentKind { get; set; }
        public bool Reconciled { get; set; } = true;
        public int CounterResets { get; set; }
        public long Repeats { get; set; }
        public FileDiagnostics Diag { get; } = new();
    }

    /// <summary>
    /// A filename-safe id for a working directory, in the shape Claude Code
    /// uses: <c>C:\Users\me\Thing</c> gives <c>C--Users-me-Thing</c>. Each
    /// character is replaced individually - collapsing runs would give the same
    /// path a different id. Changing this renames every project and orphans the
    /// archive's entries.
    /// </summary>
    public static string ProjectIdFromCwd(string cwd) =>
        EdgeDashes().Replace(UnsafeChars().Replace(cwd, "-"), "");

    [GeneratedRegex("[^A-Za-z0-9._-]")]
    private static partial Regex UnsafeChars();

    [GeneratedRegex("^-+|-+$")]
    private static partial Regex EdgeDashes();

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingUuid();

    /// <summary>Both roots Codex uses, whether or not they exist yet.</summary>
    public static string[] SessionRoots(string home) =>
        [Path.Combine(home, "sessions"), Path.Combine(home, "archived_sessions")];

    /// <summary>The roots that exist; <c>archived_sessions</c> is often absent.</summary>
    public static List<string> SessionDirs(string home) => SessionRoots(home).Where(Directory.Exists).ToList();

    public static UsageReport Parse(ParseOptions? options = null)
    {
        options ??= new ParseOptions();
        var home = options.Root ?? AppPaths.CodexHome;
        var pricing = options.Pricing ?? ModelSettings.LoadEffectivePricing(ProviderId.Codex);
        var settings = options.Settings ?? AppConfig.LoadSettings();
        var projectConfig = options.ProjectConfig ?? ProjectSettings.LoadEffective(ProviderId.Codex);
        var nowMs = (options.Now?.Invoke() ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds();

        var diagnostics = new ParseDiagnostics { ReconciledFiles = 0, ReconcileFailures = 0, CounterResets = 0, LongContextRequests = 0 };
        var sessionsRoot = SessionDirs(home).FirstOrDefault() ?? Path.Combine(home, "sessions");
        var files = Discover(home, diagnostics.Warnings);
        diagnostics.FilesScanned = files.Count;
        if (files.Count == 0)
        {
            diagnostics.Warnings.Add($"No Codex rollout files found under {home}. Set CODEX_HOME if yours live elsewhere.");
        }

        var threadNames = LoadThreadNames(home, diagnostics.Warnings);

        var pool = new StringPool();
        var fileRecords = TranscriptCache.ReadAll(
            options.CacheFile,
            [.. files.Select(f => f.Abs)],
            FileStamp.Of,
            (i, buffer) => ReadFile(files[i], nowMs, pool, buffer),
            fr => fr.Diag.Repeatable,
            WriteRecords,
            (r, i) => ReadRecords(r, files[i]));
        foreach (var fr in fileRecords)
        {
            fr.Diag.MergeInto(diagnostics);
            diagnostics.CounterResets += fr.CounterResets;
            diagnostics.DuplicateLinesSkipped += fr.Repeats;
        }

        var ordered = fileRecords
            .Select((fr, index) => (fr, index))
            .OrderBy(x => x.fr.FirstTimestampMs ?? long.MaxValue)
            .ThenBy(x => x.index)
            .Select(x => x.fr)
            .ToList();

        var acc = new Accumulator(tracksReasoning: true);
        var projectCwd = new Dictionary<string, string>(StringComparer.Ordinal);
        var mergedFrom = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var sessions = new List<SessionSummary>();
        var unpriced = new SortedSet<string>(StringComparer.Ordinal);
        var maxIdleGapSeconds = settings.MaxIdleGapMinutes * 60;
        const string Unplaced = "(unknown project)";

        // Memoised per cwd, and that is load-bearing: this runs per tick and per
        // event, and an unmemoised merge-rule cycle warned once per event.
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        string ResolveProject(string? rawCwd)
        {
            if (rawCwd is null) return Unplaced;
            if (resolved.TryGetValue(rawCwd, out var cached)) return cached;
            var sourceId = ProjectIdFromCwd(rawCwd);
            var targetId = AppConfig.ResolveProjectId(sourceId, projectConfig.Merge, diagnostics.Warnings);
            if (sourceId == targetId)
            {
                projectCwd.TryAdd(targetId, rawCwd);
            }
            else
            {
                if (!mergedFrom.TryGetValue(targetId, out var set))
                {
                    set = new SortedSet<string>(StringComparer.Ordinal);
                    mergedFrom[targetId] = set;
                }
                set.Add(sourceId);
            }
            resolved[rawCwd] = targetId;
            return targetId;
        }

        foreach (var record in ordered)
        {
            if (record.Reconciled) diagnostics.ReconciledFiles++;
            else diagnostics.ReconcileFailures++;

            // Runtime: gaps between consecutive lines, idle excluded.
            double sessionRuntime = 0;
            long? previousTick = null;
            foreach (var tick in record.Ticks)
            {
                if (previousTick is { } previous && tick.Model is not null)
                {
                    var gap = (tick.TimestampMs - previous) / 1000d;
                    if (gap > 0 && gap <= maxIdleGapSeconds)
                    {
                        sessionRuntime += gap;
                        acc.AddRuntime(
                            ResolveProject(tick.Cwd ?? record.Cwd),
                            Dates.LocalDate(tick.TimestampMs, settings.LocalUtcOffsetHours),
                            tick.Model,
                            gap,
                            Dates.LocalHour(tick.TimestampMs, settings.LocalUtcOffsetHours));
                    }
                }
                previousTick = tick.TimestampMs;
            }

            long sessionMessages = 0, sessionTokens = 0;
            double sessionCost = 0;
            string? sessionProject = null;
            var sessionModels = new List<string>();

            foreach (var ev in record.Events)
            {
                if (!sessionModels.Contains(ev.Model)) sessionModels.Add(ev.Model);
                var date = ev.TimestampMs is { } t ? Dates.LocalDate(t, settings.LocalUtcOffsetHours) : Dates.UnknownDate;
                var rate = AppConfig.GetRate(pricing, ev.Model, date);
                if (rate is null) unpriced.Add(ev.Model);
                var tokens = WithLongContext(ev, rate?.LongContext);
                if (tokens.LongContext is not null) diagnostics.LongContextRequests++;
                var cost = AppConfig.CostOf(tokens, rate);

                var projectId = ResolveProject(ev.Cwd ?? record.Cwd);
                sessionProject ??= projectId;

                if (ev.TimestampMs is { } t2 && Dates.LocalHour(t2, settings.LocalUtcOffsetHours) is { } hour)
                {
                    acc.AddHour(projectId, hour);
                }

                acc.AddMessage(projectId, date, ev.Model, tokens, cost, rate is null);
                sessionMessages++;
                sessionTokens += ev.Tokens.Total;
                sessionCost += cost;
            }

            var sessionProjectId = sessionProject ?? ResolveProject(record.Cwd);
            // A thread with no usage still needs its project to exist.
            acc.Touch(sessionProjectId, Dates.LocalDate(record.FirstTimestampMs ?? nowMs, settings.LocalUtcOffsetHours));

            sessions.Add(new SessionSummary
            {
                SessionId = record.File.SessionId,
                ProjectId = sessionProjectId,
                File = record.File.Rel,
                FirstTimestampMs = record.FirstTimestampMs,
                LastTimestampMs = record.LastTimestampMs,
                RuntimeSeconds = sessionRuntime,
                SpanSeconds = record.FirstTimestampMs is { } lo && record.LastTimestampMs is { } hi ? (hi - lo) / 1000d : 0,
                Models = sessionModels,
                Messages = sessionMessages,
                TotalTokens = sessionTokens,
                CostUsd = sessionCost,
                IsSubagent = record.IsSubagent,
                ParentSessionId = record.ParentThreadId,
                SubagentKind = record.SubagentKind,
                Title = threadNames.GetValueOrDefault(record.File.SessionId),
                // No streaming-placeholder bug here: the counters are cumulative
                // and self-checking. The flag keeps meaning what it means.
                PossiblyInaccurateOutput = false,
                SuspiciousMessageCount = 0,
            });
        }

        diagnostics.UniqueMessages = acc.Global.Combined.Messages;
        diagnostics.UnpricedModels = [.. unpriced];

        var projects = acc.Projects.Select(kv =>
        {
            var cwd = projectCwd.GetValueOrDefault(kv.Key);
            return new ProjectSummary
            {
                Id = kv.Key,
                Cwd = cwd,
                Name = projectConfig.DisplayNames.TryGetValue(kv.Key, out var display) ? display : ReportShaping.DerivedName(kv.Key, cwd),
                MergedFrom = mergedFrom.TryGetValue(kv.Key, out var m) ? m.ToList() : [],
                PerModel = kv.Value.Totals.SortedPerModel(),
                Combined = kv.Value.Totals.Combined,
                Daily = kv.Value.Daily.ToList(),
                Sessions = sessions.Where(s => s.ProjectId == kv.Key).OrderByDescending(s => s.CostUsd).ToList(),
            };
        }).ToList();

        return ReportShaping.Finish(ProviderId.Codex, sessionsRoot, settings, pricing, diagnostics, acc, projects, sessions, nowMs);
    }

    private const string PlainSuffix = ".jsonl";
    private const string ZstdSuffix = ".zst";

    private static bool IsCompressed(string file) => file.EndsWith(PlainSuffix + ZstdSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The compressed name of a plain rollout, or the plain name of a compressed one.</summary>
    private static string OtherForm(string file) => IsCompressed(file) ? file[..^ZstdSuffix.Length] : file + ZstdSuffix;

    /// <summary>Opens a rollout in whichever form it is in now: Codex can swap the two after the folder was listed.</summary>
    internal static ByteLineReader Open(string file, LineBuffer buffer)
    {
        try
        {
            return ByteLineReader.Open(file, buffer);
        }
        catch (FileNotFoundException) when (File.Exists(OtherForm(file)))
        {
            return ByteLineReader.Open(OtherForm(file), buffer);
        }
    }

    private static List<DiscoveredFile> Discover(string home, List<string> warnings)
    {
        var result = new List<DiscoveredFile>();
        foreach (var root in SessionDirs(home)) Walk(root);
        return result;

        void Walk(string dir)
        {
            string[] entries, subdirs;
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
            var plain = entries.Where(f => f.EndsWith(PlainSuffix, StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in entries.Order(StringComparer.Ordinal))
            {
                if (!plain.Contains(file) && (!IsCompressed(file) || plain.Contains(OtherForm(file)))) continue;
                var stem = Path.GetFileNameWithoutExtension(IsCompressed(file) ? OtherForm(file) : file);
                var match = TrailingUuid().Match(stem);
                result.Add(new DiscoveredFile(file, Path.GetRelativePath(home, file).Replace('\\', '/'), match.Success ? match.Value : stem));
            }
            foreach (var sub in subdirs.Order(StringComparer.Ordinal)) Walk(sub);
        }
    }

    /// <summary>
    /// Thread id to name, from Codex's own <c>session_index.jsonl</c>. Only
    /// <c>id</c> and <c>thread_name</c> are read. Optional and cosmetic.
    /// </summary>
    public static Dictionary<string, string> LoadThreadNames(string home, List<string> warnings)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var file = Path.Combine(home, "session_index.jsonl");
        if (!File.Exists(file)) return names;
        try
        {
            foreach (var line in File.ReadLines(file))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    if (Guards.StringField(doc.RootElement, "id") is { } id && Guards.StringField(doc.RootElement, "thread_name") is { } name)
                    {
                        names[id] = name;
                    }
                }
                catch (JsonException)
                {
                    // One bad line does not invalidate the rest of the index.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"Could not read the Codex session index: {ex.Message}");
        }
        return names;
    }

    /// <summary>
    /// Per-turn usage as the delta of the running totals. A field going
    /// backwards means the counter restarted (a context reset): it is taken as
    /// a fresh baseline, never as negative usage.
    /// </summary>
    private static TokenCounts Delta(RawTotals previous, RawTotals current, out bool reset)
    {
        var anyReset = false;
        long Step(long before, long after)
        {
            var diff = after - before;
            if (diff >= 0) return diff;
            anyReset = true;
            return after;
        }

        var input = Step(previous.Input, current.Input);
        var cached = Step(previous.Cached, current.Cached);
        var cacheWrite = Step(previous.CacheWrite, current.CacheWrite);
        var output = Step(previous.Output, current.Output);
        var reasoning = Step(previous.Reasoning, current.Reasoning);
        reset = anyReset;

        return new TokenCounts(
            Input: Math.Max(0, input - cached), // Trap 2
            Output: output,
            CacheRead: cached,
            CacheWrite5m: cacheWrite,
            CacheWrite1h: 0,
            Reasoning: reasoning);
    }

    /// <summary>
    /// A turn's tokens, marked as long-context when its prompt is over the model's
    /// threshold: the whole request is then billed at the tier's rates, so all
    /// five buckets go into the subset. Unchanged for a model with no tier.
    /// </summary>
    private static TokenCounts WithLongContext(in UsageEvent ev, LongContextRule? rule) =>
        rule is not null && ev.PromptTokens > rule.AboveInputTokens
            ? ev.Tokens with { LongContext = ev.Tokens.Priced }
            : ev.Tokens;

    /// <summary>A running total as it appeared on a line, and whether it was there.</summary>
    private struct Usage
    {
        public bool Present, HasInput;
        public long Input, Cached, CacheWrite, Output, Reasoning, Total;

        public readonly RawTotals Totals => new(Input, Cached, CacheWrite, Output, Reasoning, Total);
    }

    /// <summary>The fields one rollout line contributes. Everything else is skipped unread.</summary>
    private struct Line
    {
        public string? Type, Timestamp;
        public string? PayloadType, Cwd, Model, ParentThreadId, ThreadSource, SubagentKind;
        public Usage InfoTotal, InfoLast, PayloadTotal, PayloadLast;
    }

    private static FileRecords ReadFile(DiscoveredFile file, long nowMs, StringPool pool, LineBuffer buffer)
    {
        var fr = new FileRecords(file);
        string? currentModel = null, currentCwd = null;
        RawTotals previous = default;
        var havePrevious = false;
        // Readings counted before the file named any model: always the first
        // `unattributed` events, since a model once known stays known.
        var unattributed = 0;

        void SetModel(string model)
        {
            currentModel = pool.Get(model);
            for (var i = 0; i < unattributed; i++) fr.Events[i] = fr.Events[i] with { Model = currentModel };
            unattributed = 0;
        }

        try
        {
            using var reader = Open(file.Abs, buffer);
            while (reader.TryReadLine(out var bytes))
            {
                if (bytes.IsEmpty) continue;
                fr.Diag.LinesRead++;

                Line line;
                try
                {
                    // `null`, a bare number or an array is valid JSON and unusable here.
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
                if (ts is { } t)
                {
                    if (fr.FirstTimestampMs is null || t < fr.FirstTimestampMs) fr.FirstTimestampMs = t;
                    if (fr.LastTimestampMs is null || t > fr.LastTimestampMs) fr.LastTimestampMs = t;
                }

                if (line.Type == "session_meta")
                {
                    if (line.Cwd is { } cwd)
                    {
                        currentCwd = pool.Get(cwd);
                        fr.Cwd ??= currentCwd;
                    }
                    // Present on every subagent rollout, absent on a real chat.
                    if (line.ParentThreadId is { } parent) fr.ParentThreadId ??= parent;
                    if (line.ThreadSource == "subagent")
                    {
                        fr.IsSubagent = true;
                        // `source: { subagent: { other: "guardian" } }` - the shape
                        // has moved before, so it is read defensively.
                        fr.SubagentKind ??= line.SubagentKind ?? "subagent";
                    }
                    // Some schema versions carried the model here.
                    if (line.Model is { } model) SetModel(model);
                }
                else if (line.Type == "turn_context")
                {
                    if (line.Model is { } model) SetModel(model);
                    if (line.Cwd is { } cwd)
                    {
                        currentCwd = pool.Get(cwd);
                        fr.Cwd ??= currentCwd;
                    }
                }
                else if (line.Type == "event_msg" && line.PayloadType == "token_count")
                {
                    var totals = line.InfoTotal.Present ? line.InfoTotal : line.PayloadTotal;
                    // Older shapes, and a null `info` on an aborted turn, carry
                    // no running total. Skipped, not guessed at.
                    if (!totals.Present)
                    {
                        fr.Diag.LinesUnparseable++;
                        continue;
                    }

                    fr.Diag.AssistantLines++;
                    var current = totals.Totals;

                    // Trap 1: identical running totals say nothing new, however
                    // large their last_token_usage looks.
                    if (havePrevious && current == previous)
                    {
                        fr.Repeats++;
                        continue;
                    }

                    var tokens = Delta(havePrevious ? previous : default, current, out var reset);
                    if (reset) fr.CounterResets++;
                    previous = current;
                    havePrevious = true;

                    // The independent check: Codex's own figure for the turn.
                    var last = line.InfoLast.Present ? line.InfoLast : line.PayloadLast;
                    if (last.Present)
                    {
                        var derived = tokens.Input + tokens.CacheRead + tokens.Output + tokens.CacheWrite5m;
                        if (last.Total != derived) fr.Reconciled = false;
                    }

                    // A file that never names a model keeps "(unknown)", which
                    // the report then lists as unpriced rather than as $0.
                    if (currentModel is null) unattributed++;
                    // Without Codex's own figure the delta is the best estimate; it
                    // is the same number whenever the file reconciles.
                    var prompt = last.Present && last.HasInput ? last.Input : tokens.Input + tokens.CacheRead;
                    fr.Events.Add(new UsageEvent(ts, currentModel ?? "(unknown)", currentCwd, tokens, prompt));
                }

                if (ts is { } tickMs) fr.Ticks.Add(new Tick(tickMs, currentModel, currentCwd));
            }
            fr.Diag.CountOversized(reader, file.Rel);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ZstdSharp.ZstdException)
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
        w.Optional(fr.LastTimestampMs);
        w.Shared(fr.Cwd);
        w.Write(fr.IsSubagent);
        w.Shared(fr.ParentThreadId);
        w.Shared(fr.SubagentKind);
        w.Write(fr.Reconciled);
        w.Write(fr.CounterResets);
        w.Write(fr.Repeats);

        w.Write(fr.Events.Count);
        foreach (var ev in fr.Events)
        {
            w.Optional(ev.TimestampMs);
            w.Shared(ev.Model);
            w.Shared(ev.Cwd);
            w.Write7BitEncodedInt64(ev.Tokens.Input);
            w.Write7BitEncodedInt64(ev.Tokens.Output);
            w.Write7BitEncodedInt64(ev.Tokens.CacheRead);
            w.Write7BitEncodedInt64(ev.Tokens.CacheWrite5m);
            w.Optional(ev.Tokens.Reasoning);
            w.Write7BitEncodedInt64(ev.PromptTokens);
        }

        w.Write(fr.Ticks.Count);
        long previous = 0;
        foreach (var tick in fr.Ticks)
        {
            // As the step from the line before: a byte or two instead of eight.
            w.Write7BitEncodedInt64(tick.TimestampMs - previous);
            previous = tick.TimestampMs;
            w.Shared(tick.Model);
            w.Shared(tick.Cwd);
        }
    }

    private static FileRecords ReadRecords(CacheReader r, DiscoveredFile file)
    {
        var fr = new FileRecords(file);
        fr.Diag.Read(r);
        fr.FirstTimestampMs = r.Optional();
        fr.LastTimestampMs = r.Optional();
        fr.Cwd = r.Shared();
        fr.IsSubagent = r.ReadBoolean();
        fr.ParentThreadId = r.Shared();
        fr.SubagentKind = r.Shared();
        fr.Reconciled = r.ReadBoolean();
        fr.CounterResets = r.ReadInt32();
        fr.Repeats = r.ReadInt64();

        var events = r.ReadInt32();
        fr.Events.Capacity = events;
        for (var n = 0; n < events; n++)
        {
            fr.Events.Add(new UsageEvent(
                TimestampMs: r.Optional(),
                Model: r.Shared()!,
                Cwd: r.Shared(),
                Tokens: new TokenCounts(
                    Input: r.Read7BitEncodedInt64(),
                    Output: r.Read7BitEncodedInt64(),
                    CacheRead: r.Read7BitEncodedInt64(),
                    CacheWrite5m: r.Read7BitEncodedInt64(),
                    CacheWrite1h: 0,
                    Reasoning: r.Optional()),
                PromptTokens: r.Read7BitEncodedInt64()));
        }

        var ticks = r.ReadInt32();
        fr.Ticks.Capacity = ticks;
        long previous = 0;
        for (var n = 0; n < ticks; n++) fr.Ticks.Add(new Tick(previous += r.Read7BitEncodedInt64(), r.Shared(), r.Shared()));
        return fr;
    }

    /// <summary>Reads the fields a rollout line carries; false when the root is not an object.</summary>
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
            else if (r.ValueTextEquals("payload"u8))
            {
                if (!Json.EnterObject(ref r)) continue;
                ScanPayload(ref r, ref line);
            }
            else Json.SkipValue(ref r);
        }
        Json.End(ref r);
        return true;
    }

    private static void ScanPayload(ref Utf8JsonReader r, ref Line line)
    {
        while (Json.NextProperty(ref r))
        {
            if (r.ValueTextEquals("type"u8)) line.PayloadType = Json.String(ref r);
            else if (r.ValueTextEquals("cwd"u8)) line.Cwd = Json.String(ref r);
            else if (r.ValueTextEquals("model"u8)) line.Model = Json.String(ref r);
            else if (r.ValueTextEquals("parent_thread_id"u8)) line.ParentThreadId = Json.String(ref r);
            else if (r.ValueTextEquals("thread_source"u8)) line.ThreadSource = Json.String(ref r);
            else if (r.ValueTextEquals("total_token_usage"u8)) line.PayloadTotal = ScanUsage(ref r);
            else if (r.ValueTextEquals("last_token_usage"u8)) line.PayloadLast = ScanUsage(ref r);
            else if (r.ValueTextEquals("info"u8))
            {
                if (!Json.EnterObject(ref r)) continue;
                while (Json.NextProperty(ref r))
                {
                    if (r.ValueTextEquals("total_token_usage"u8)) line.InfoTotal = ScanUsage(ref r);
                    else if (r.ValueTextEquals("last_token_usage"u8)) line.InfoLast = ScanUsage(ref r);
                    else Json.SkipValue(ref r);
                }
            }
            else if (r.ValueTextEquals("source"u8))
            {
                if (!Json.EnterObject(ref r)) continue;
                while (Json.NextProperty(ref r))
                {
                    if (r.ValueTextEquals("subagent"u8))
                    {
                        if (!Json.EnterObject(ref r)) continue;
                        string? other = null, kind = null, type = null;
                        while (Json.NextProperty(ref r))
                        {
                            if (r.ValueTextEquals("other"u8)) other = Json.String(ref r);
                            else if (r.ValueTextEquals("kind"u8)) kind = Json.String(ref r);
                            else if (r.ValueTextEquals("type"u8)) type = Json.String(ref r);
                            else Json.SkipValue(ref r);
                        }
                        line.SubagentKind = other ?? kind ?? type;
                    }
                    else Json.SkipValue(ref r);
                }
            }
            else Json.SkipValue(ref r);
        }
    }

    private static Usage ScanUsage(ref Utf8JsonReader r)
    {
        var usage = default(Usage);
        if (!Json.EnterObject(ref r)) return usage;
        usage.Present = true;
        while (Json.NextProperty(ref r))
        {
            if (r.ValueTextEquals("input_tokens"u8))
            {
                usage.Input = Json.Count(ref r);
                usage.HasInput = true;
            }
            else if (r.ValueTextEquals("cached_input_tokens"u8)) usage.Cached = Json.Count(ref r);
            else if (r.ValueTextEquals("cache_write_input_tokens"u8)) usage.CacheWrite = Json.Count(ref r);
            else if (r.ValueTextEquals("output_tokens"u8)) usage.Output = Json.Count(ref r);
            else if (r.ValueTextEquals("reasoning_output_tokens"u8)) usage.Reasoning = Json.Count(ref r);
            else if (r.ValueTextEquals("total_tokens"u8)) usage.Total = Json.Count(ref r);
            else Json.SkipValue(ref r);
        }
        return usage;
    }
}
