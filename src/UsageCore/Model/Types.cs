namespace UsageCore.Model;

/// <summary>The coding agents this app reports on.</summary>
public enum ProviderId
{
    Claude,
    Codex,
    Antigravity,

    /// <summary>
    /// Not an agent: the three agents' reports merged (<c>Combining.ReportMerge</c>).
    /// Last, so the others keep their numbers. Never parsed, never archived.
    /// </summary>
    Combined,
}

/// <summary>First day of the week in the activity heat map.</summary>
public enum WeekStart
{
    Monday,
    Sunday,
    Saturday,
}

/// <summary>Rates in USD per million tokens.</summary>
/// <param name="LongContext">
/// A dearer tier for requests with a long prompt, as OpenAI bills its newer
/// models. A property of the rate card rather than of a price: a custom rate set
/// in the app keeps the card's tier (<c>ModelSettings.WithCustomRates</c>).
/// </param>
public sealed record ModelRate(
    double Input,
    double CacheWrite5m,
    double CacheWrite1h,
    double CacheRead,
    double Output,
    LongContextRule? LongContext = null);

/// <summary>
/// A request whose prompt (cached part included) is over
/// <see cref="AboveInputTokens"/> is billed at <see cref="InputMultiplier"/> x the
/// input AND cache rates and <see cref="OutputMultiplier"/> x the output rate, for
/// the whole request. The Codex and Antigravity parsers classify requests against it.
/// </summary>
public sealed record LongContextRule(long AboveInputTokens, double InputMultiplier, double OutputMultiplier);

/// <summary>The five priced buckets on their own.</summary>
public readonly record struct PricedTokens(long Input, long Output, long CacheRead, long CacheWrite5m, long CacheWrite1h)
{
    public PricedTokens Plus(in PricedTokens other) => new(
        Input + other.Input,
        Output + other.Output,
        CacheRead + other.CacheRead,
        CacheWrite5m + other.CacheWrite5m,
        CacheWrite1h + other.CacheWrite1h);
}

/// <summary>A rate from a day on (a day key, inclusive).</summary>
public sealed record DatedRate(string From, ModelRate Rate);

public sealed class PricingConfig
{
    public string Currency { get; init; } = "USD";
    public string? LastVerified { get; init; }
    /// <summary>Each model's rate: its first one, when <see cref="Changes"/> gives it later ones.</summary>
    public Dictionary<string, ModelRate> Models { get; init; } = new(StringComparer.Ordinal);

    /// <summary>
    /// A model's later rates, earliest first. A day is priced at the rate in
    /// force on it, so a price that changes leaves the days before it alone.
    /// </summary>
    public Dictionary<string, List<DatedRate>> Changes { get; init; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Model strings seen in transcripts that are PRICED as another entry without
    /// being renamed. Codex logs its automated review turns as
    /// <c>codex-auto-review</c>, which is GPT-5.3-Codex wearing a job title; the
    /// alias prices it correctly while the charts keep it as its own band.
    /// </summary>
    public Dictionary<string, string> Aliases { get; init; } = new(StringComparer.Ordinal);

    /// <summary>Where this card came from: "built-in" or the override file's path.</summary>
    public string Source { get; init; } = "built-in";
}

public sealed record Settings(
    double LocalUtcOffsetHours,
    WeekStart WeekStartsOn,
    double MaxIdleGapMinutes,
    double SuspiciousOutputTokens,
    double SuspiciousContextTokens,
    int ProjectDonutSlices = Config.AppConfig.DefaultProjectDonutSlices);

/// <summary>
/// The five priced token buckets, cache writes split by TTL.
/// </summary>
/// <remarks>
/// Codex maps onto the same five: <c>cached_input_tokens</c> becomes
/// <see cref="CacheRead"/>, and <see cref="Input"/> carries only the uncached
/// remainder, because OpenAI's <c>input_tokens</c> already includes the cached
/// part. <see cref="Reasoning"/> is NOT a sixth bucket: it is already inside
/// <see cref="Output"/>, reported by Codex only, and never summed or priced.
/// <see cref="LongContext"/> is not extra tokens either: it is the part of the
/// five that came from long-context requests (Codex only), a subset kept so
/// <c>CostOf</c> can charge the tier's surcharge on it.
/// </remarks>
public readonly record struct TokenCounts(
    long Input,
    long Output,
    long CacheRead,
    long CacheWrite5m,
    long CacheWrite1h,
    long? Reasoning = null,
    PricedTokens? LongContext = null)
{
    /// <summary>The five priced buckets. Reasoning is deliberately left out.</summary>
    public long Total => Input + Output + CacheRead + CacheWrite5m + CacheWrite1h;

    /// <summary>The five buckets alone.</summary>
    public PricedTokens Priced => new(Input, Output, CacheRead, CacheWrite5m, CacheWrite1h);
}

/// <summary>A cell of aggregated usage: tokens, derived cost and runtime.</summary>
public sealed class UsageCell
{
    public long Input { get; set; }
    public long Output { get; set; }
    public long CacheRead { get; set; }
    public long CacheWrite5m { get; set; }
    public long CacheWrite1h { get; set; }

    /// <summary>
    /// Null means "this agent does not report reasoning" - which is not the same
    /// claim as a measured zero. Claude Code cells leave it null.
    /// </summary>
    public long? Reasoning { get; set; }

    /// <summary>
    /// The part of the five buckets that came from long-context requests; null
    /// when none did. Kept on every cell, the archive's included, so a stored day
    /// can be priced again without losing the surcharge. See <see cref="TokenCounts"/>.
    /// </summary>
    public PricedTokens? LongContext { get; set; }

    /// <summary>The tokens this cell prices, long-context subset included.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public TokenCounts Tokens => new(Input, Output, CacheRead, CacheWrite5m, CacheWrite1h, Reasoning, LongContext);

    /// <summary>De-duplicated assistant messages (Codex: billed requests).</summary>
    public long Messages { get; set; }
    public double RuntimeSeconds { get; set; }

    /// <summary>
    /// <see cref="RuntimeSeconds"/> split by the local hour each gap ended in,
    /// 24 values, for the time-of-day chart. Kept on combined cells only (a
    /// model's cell leaves it null), and archived with the day. Null with
    /// runtime above zero means the hours are not known: a day archived before
    /// they were recorded, or a sum that includes one.
    /// </summary>
    public double[]? RuntimeByHour { get; set; }

    /// <summary>Whether <see cref="RuntimeByHour"/> describes all of the runtime (true for a cell with none).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HoursKnown => RuntimeByHour is not null || RuntimeSeconds == 0;

    public long TotalTokens { get; set; }

    /// <summary>Estimated USD. Zero when unpriced - check <see cref="Unpriced"/>.</summary>
    public double CostUsd { get; set; }
    public bool Unpriced { get; set; }

    public static UsageCell Empty(bool tracksReasoning) =>
        new() { Reasoning = tracksReasoning ? 0 : null };

    /// <summary>Adds one message's tokens and cost.</summary>
    public void AddMessage(in TokenCounts tokens, double cost)
    {
        Input += tokens.Input;
        Output += tokens.Output;
        CacheRead += tokens.CacheRead;
        CacheWrite5m += tokens.CacheWrite5m;
        CacheWrite1h += tokens.CacheWrite1h;
        if (Reasoning is not null) Reasoning += tokens.Reasoning ?? 0;
        AddLongContext(tokens.LongContext);
        Messages += 1;
        TotalTokens += tokens.Total;
        CostUsd += cost;
    }

    /// <summary>Adds another aggregated cell into this one.</summary>
    public void AddCell(UsageCell other)
    {
        Input += other.Input;
        Output += other.Output;
        CacheRead += other.CacheRead;
        CacheWrite5m += other.CacheWrite5m;
        CacheWrite1h += other.CacheWrite1h;
        if (other.Reasoning is not null) Reasoning = (Reasoning ?? 0) + other.Reasoning;
        AddLongContext(other.LongContext);
        Messages += other.Messages;
        // Hours survive a sum only when both sides know theirs: a day whose
        // archive predates the hours would otherwise pass as a quiet part.
        if (!HoursKnown || !other.HoursKnown) RuntimeByHour = null;
        else if (other.RuntimeByHour is { } add)
        {
            RuntimeByHour ??= new double[24];
            for (var h = 0; h < 24; h++) RuntimeByHour[h] += add[h];
        }
        RuntimeSeconds += other.RuntimeSeconds;
        TotalTokens += other.TotalTokens;
        CostUsd += other.CostUsd;
        Unpriced |= other.Unpriced;
    }

    /// <summary>Adds runtime that ended in a local hour, to the total and to that hour.</summary>
    public void AddRuntimeAt(int hour, double seconds)
    {
        if (HoursKnown)
        {
            RuntimeByHour ??= new double[24];
            RuntimeByHour[hour] += seconds;
        }
        RuntimeSeconds += seconds;
    }

    /// <summary>
    /// Every sum of cells goes through here, because a sum that dropped the
    /// subset would keep its cost right and lose the surcharge on the next
    /// re-pricing.
    /// </summary>
    private void AddLongContext(PricedTokens? other)
    {
        if (other is { } add) LongContext = LongContext is { } have ? have.Plus(add) : add;
    }

    public UsageCell Clone()
    {
        var copy = (UsageCell)MemberwiseClone();
        copy.RuntimeByHour = RuntimeByHour?.ToArray();
        return copy;
    }
}

/// <summary>Per-model cells plus their combined total.</summary>
public sealed class UsageBucket
{
    /// <summary>Ordered by total tokens, largest first.</summary>
    public Dictionary<string, UsageCell> PerModel { get; init; } = new(StringComparer.Ordinal);
    public UsageCell Combined { get; init; } = new();
}

public sealed class DailyEntry
{
    /// <summary>YYYY-MM-DD in the configured offset, or <see cref="Dates.UnknownDate"/>.</summary>
    public required string Date { get; init; }
    public Dictionary<string, UsageCell> PerModel { get; init; } = new(StringComparer.Ordinal);
    public UsageCell Combined { get; init; } = new();
}

public sealed class SessionSummary
{
    public required string SessionId { get; init; }
    public required string ProjectId { get; init; }

    /// <summary>Path relative to the transcript root, for traceability.</summary>
    public required string File { get; init; }
    public long? FirstTimestampMs { get; init; }
    public long? LastTimestampMs { get; init; }

    /// <summary>Gap-summed active time, idle stretches excluded.</summary>
    public double RuntimeSeconds { get; init; }

    /// <summary>First-to-last span, kept for comparison only. Overstates ~6x.</summary>
    public double SpanSeconds { get; init; }
    public List<string> Models { get; init; } = [];
    public long Messages { get; init; }
    public long TotalTokens { get; init; }
    public double CostUsd { get; init; }
    public bool IsSubagent { get; init; }

    /// <summary>
    /// The chat this transcript belongs to, when it is not one itself. Codex
    /// records <c>parent_thread_id</c>; Claude Code encodes it in the path
    /// (<c>&lt;session-id&gt;/subagents/agent-*.jsonl</c>). Null for a real chat.
    /// </summary>
    public string? ParentSessionId { get; init; }

    /// <summary>What kind of subagent, when the transcript says. Codex: "guardian".</summary>
    public string? SubagentKind { get; init; }

    /// <summary>Human-readable thread name, where the agent keeps one. Codex only.</summary>
    public string? Title { get; init; }

    /// <summary>A message still looked like a placeholder output_tokens after recovery.</summary>
    public bool PossiblyInaccurateOutput { get; init; }
    public int SuspiciousMessageCount { get; init; }
}

public sealed class ProjectSummary
{
    /// <summary>
    /// Claude Code: the encoded directory name under .claude/projects.
    /// Codex: the same shape, minted from the working directory.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>Real working directory, recovered from the transcripts.</summary>
    public string? Cwd { get; init; }
    public required string Name { get; init; }

    /// <summary>Directories folded into this one by a merge rule.</summary>
    public List<string> MergedFrom { get; init; } = [];
    public Dictionary<string, UsageCell> PerModel { get; init; } = new(StringComparer.Ordinal);
    public UsageCell Combined { get; init; } = new();
    public List<DailyEntry> Daily { get; init; } = [];
    public List<SessionSummary> Sessions { get; init; } = [];

    /// <summary>
    /// The same twelve activity stats the overview shows, for this project
    /// alone. Null only on a report built by something other than the parsers.
    /// </summary>
    public ActivityStats? Activity { get; set; }

    /// <summary>
    /// Combined reports only: each agent's share of this project, and the
    /// agents' own projects it was built from. Null on an agent's report.
    /// </summary>
    public List<AgentShare>? Agents { get; init; }
    public List<ProjectSource>? Sources { get; init; }
}

/// <summary>One agent's part of a combined total: its usage, and its spend and tokens per day.</summary>
public sealed class AgentShare
{
    public required ProviderId Provider { get; init; }
    public UsageCell Combined { get; init; } = new();

    /// <summary>Spend per day key, for the "by agent" chart.</summary>
    public Dictionary<string, double> DailyCost { get; init; } = new(StringComparer.Ordinal);

    /// <summary>Tokens per day key, for the same chart by tokens.</summary>
    public Dictionary<string, long> DailyTokens { get; init; } = new(StringComparer.Ordinal);
}

/// <summary>An agent's own project that a combined project was built from.</summary>
public sealed record ProjectSource(ProviderId Provider, string ProjectId, string Name, string? Cwd);

public sealed class ParseDiagnostics
{
    public int FilesScanned { get; set; }
    public int FilesFailed { get; set; }
    public long LinesRead { get; set; }
    public long LinesUnparseable { get; set; }
    public long AssistantLines { get; set; }

    /// <summary>Unique (message.id, requestId) pairs - Codex: billed turns.</summary>
    public long UniqueMessages { get; set; }

    /// <summary>Claude Code: replays and streaming partials. Codex: repeated readings.</summary>
    public long DuplicateLinesSkipped { get; set; }

    /// <summary>Claude Code only: output_tokens recovered from a later streaming line.</summary>
    public long OutputTokensRecovered { get; set; }

    /// <summary>
    /// Codex: files whose deltas matched Codex's own per-turn figures.
    /// Antigravity: files whose request rows matched the usage on their steps.
    /// </summary>
    public int? ReconciledFiles { get; set; }

    /// <summary>Codex and Antigravity. Non-zero is how you find out the schema has moved.</summary>
    public int? ReconcileFailures { get; set; }

    /// <summary>Codex only: running counter went backwards (context reset).</summary>
    public int? CounterResets { get; set; }

    /// <summary>
    /// Codex and Antigravity: billed turns whose prompt was over their model's
    /// long-context threshold, and so carry the tier's surcharge (<see cref="ModelRate.LongContext"/>).
    /// </summary>
    public long? LongContextRequests { get; set; }

    /// <summary>Timestamps before 2000 or over a year ahead. Their tokens still count.</summary>
    public long ImplausibleTimestamps { get; set; }
    public List<string> UnpricedModels { get; set; } = [];

    /// <summary>Projects that held nothing but replayed history.</summary>
    public List<string> EmptyProjectsHidden { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

/// <summary>The single biggest chat on one axis - the record behind a "peak" card.</summary>
public sealed class SessionRecord
{
    public required string SessionId { get; init; }
    public required string ProjectId { get; init; }
    public required string ProjectName { get; init; }

    /// <summary>Local day the chat started, or null when untimed.</summary>
    public string? Date { get; init; }
    public long TotalTokens { get; init; }

    /// <summary>The chat's OWN runtime: subagents run inside its wall clock.</summary>
    public double RuntimeSeconds { get; init; }
    public double CostUsd { get; init; }
    public bool IsSubagent { get; init; }
    public string? Title { get; init; }

    /// <summary>Subagent transcripts folded in. Their tokens and cost are included.</summary>
    public int SubagentThreads { get; init; }
}

public sealed class ActivityStats
{
    /// <summary>All transcript files, subagents included.</summary>
    public int Sessions { get; init; }
    public int SubagentSessions { get; init; }
    public long Messages { get; init; }
    public long TotalTokens { get; init; }
    public int ActiveDays { get; init; }

    /// <summary>Consecutive active days ending today or yesterday.</summary>
    public int CurrentStreakDays { get; init; }
    public int LongestStreakDays { get; init; }

    /// <summary>Local hour 0-23 with the most messages, or null with no data.</summary>
    public int? PeakHour { get; init; }
    public int[] HourHistogram { get; init; } = new int[24];

    /// <summary>Model with the most tokens, excluding &lt;synthetic&gt;.</summary>
    public string? FavoriteModel { get; init; }
    public SessionRecord? PeakSession { get; init; }
    public SessionRecord? LongestSession { get; init; }
}

/// <summary>
/// What span of time the report describes. Agents delete their own transcripts,
/// so the live files are a moving window; the archive keeps what they drop.
/// </summary>
public sealed class HistoryCoverage
{
    public string? EarliestDate { get; init; }
    public string? LatestDate { get; init; }
    public string? LiveEarliestDate { get; init; }

    /// <summary>Days held only by the archive - their transcripts are gone.</summary>
    public int ArchivedOnlyDays { get; init; }
    public bool Restored => ArchivedOnlyDays > 0;
}

public sealed class UsageReport
{
    public ProviderId Provider { get; init; }
    public DateTimeOffset GeneratedAt { get; init; }
    public required string TranscriptsDir { get; init; }
    public required Settings Settings { get; init; }
    public string? PricingLastVerified { get; init; }
    public string PricingSource { get; init; } = "built-in";
    public required ParseDiagnostics Diagnostics { get; init; }
    public required ActivityStats Activity { get; init; }
    public required UsageBucket Global { get; init; }
    public List<DailyEntry> Daily { get; init; } = [];
    public List<ProjectSummary> Projects { get; init; } = [];

    /// <summary>Null only when the archive was not applied.</summary>
    public HistoryCoverage? Coverage { get; init; }

    /// <summary>
    /// The rate each model in the report is priced at, and where it came from.
    /// Filled in by <c>UsageService</c>; null on a bare parser result.
    /// </summary>
    public Dictionary<string, ModelRateInfo>? ModelRates { get; set; }

    /// <summary>Combined reports only: each agent's share of the whole. Null on an agent's report.</summary>
    public List<AgentShare>? Agents { get; init; }
}

/// <summary>Where one model's rate comes from, for the Model prices table.</summary>
public enum RateSource
{
    /// <summary>The rate card (built in, or the config folder's replacement).</summary>
    Card,

    /// <summary>The user's own rate, set from the app. Wins over the card.</summary>
    Custom,

    /// <summary>Priced as another model (Codex's <c>codex-auto-review</c>).</summary>
    Alias,

    /// <summary>No rate anywhere: the model is UNPRICED.</summary>
    None,
}

/// <param name="Rate">The rate in force today.</param>
/// <param name="OnCard">True when the card has a rate of its own, so a custom rate can be reset to it.</param>
/// <param name="Schedule">Every rate the card gives it, when there is more than one; the first has an empty <c>From</c>. Null under a custom rate, which holds for every day.</param>
public sealed record ModelRateInfo(ModelRate? Rate, RateSource Source, string? AliasOf, bool OnCard, IReadOnlyList<DatedRate>? Schedule = null);
