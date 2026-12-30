using UsageCore;
using UsageCore.Model;
using UsageCore.Parsing;

namespace UsageApp.Views;

/// <summary>
/// Stand-in data for a page's skeleton: the page is built from it and then
/// turned into shapes (<see cref="Skeleton.Apply"/>), so the skeleton has the
/// page's own sections, headings and heights and nothing moves when the real
/// numbers land. The figures are never shown, only their shapes. A section
/// built only when the report has something (an agent split, a date range)
/// needs that something here, or it is missing from the skeleton.
/// </summary>
public static class Placeholder
{
    private const int Days = 30;

    /// <summary>Development only: every page shows its skeleton, so it can be captured beside the page.</summary>
    private static readonly bool Forced = Environment.GetEnvironmentVariable("AIUSAGE_DEBUG_SKELETON") == "1";

    /// <summary>The real report, or null while there is none or while skeletons are forced.</summary>
    public static UsageReport? Real(UsageReport? report) => Forced ? null : report;

    /// <summary>The usual count on the owner's own pages (2026-12-22), All agents holding every agent's.</summary>
    private static string[] Models(ProviderId provider) =>
        [.. Enumerable.Range(0, provider == ProviderId.Combined ? 12 : 6).Select(i => $"model-{(char)('a' + i)}")];

    /// <summary>Each agent's part of All agents, dearest first.</summary>
    private static readonly (ProviderId Agent, double Part)[] Agents = [(ProviderId.Claude, 0.6), (ProviderId.Codex, 0.3), (ProviderId.Antigravity, 0.1)];

    /// <summary>A month of activity across six projects; <paramref name="projectId"/> is one of them.</summary>
    public static UsageReport Report(ProviderId provider, string? projectId = null)
    {
        var now = DateTimeOffset.Now;
        var offset = TimeZoneInfo.Local.GetUtcOffset(now).TotalHours;
        var today = Dates.ToDate(Dates.LocalDate(now.ToUnixTimeMilliseconds(), offset));
        var models = Models(provider);
        var combined = provider == ProviderId.Combined;
        var ids = new List<string> { projectId ?? "project-1" };
        for (var i = 2; ids.Count < 6; i++) ids.Add($"project-{i}");

        var projects = ids.Select((id, p) => new ProjectSummary
        {
            Id = id, Name = "Project name", Cwd = @"C:\Users\name\Projects\Project name", Daily = [], Agents = combined ? Shares() : null,
        }).ToList();
        var daily = new List<DailyEntry>();
        var global = new UsageBucket();
        var agents = combined ? Shares() : null;
        for (var d = Days - 1; d >= 0; d--)
        {
            var date = Dates.ToKey(today.AddDays(-d));
            var day = new DailyEntry { Date = date };
            // One day well above trend, which gives Daily combined spend its second line.
            var burst = d == Days / 2 ? 12 : 1;
            for (var p = 0; p < projects.Count; p++)
            {
                var entry = new DailyEntry { Date = date };
                // A project uses about half the models, two on a day: every model on
                // every day made its day-by-model table 360 rows long.
                var used = models.Length / 2 + 1;
                for (var m = 0; m < 2; m++)
                {
                    var model = models[(p * 2 + (d + m * 2) % used) % models.Length];
                    var cell = Cell(burst * (1 + (d * 7 + p * 3 + m * 5) % 11 / (p + 1.0)));
                    Add(entry.PerModel, model, cell);
                    entry.Combined.AddCell(cell);
                    Add(day.PerModel, model, cell);
                    day.Combined.AddCell(cell);
                    Add(global.PerModel, model, cell);
                    global.Combined.AddCell(cell);
                    Add(projects[p].PerModel, model, cell);
                    projects[p].Combined.AddCell(cell);
                }
                Split(projects[p].Agents, date, entry.Combined);
                projects[p].Daily.Add(entry);
            }
            daily.Add(day);
            Split(agents, date, day.Combined);
        }

        var activity = new ActivityStats
        {
            Sessions = 120, Messages = 4000, TotalTokens = global.Combined.TotalTokens, ActiveDays = Days,
            CurrentStreakDays = Days, LongestStreakDays = Days, PeakHour = 15, FavoriteModel = models[0],
            PeakSession = Record(ids[0], today), LongestSession = Record(ids[0], today),
        };
        foreach (var p in projects) p.Activity = activity;
        return new UsageReport
        {
            Provider = provider,
            GeneratedAt = now,
            TranscriptsDir = "",
            Settings = new Settings(offset, WeekStart.Saturday, 30, 0, 0),
            Diagnostics = new ParseDiagnostics(),
            Activity = activity,
            Global = global,
            Daily = daily,
            Projects = [.. projects.OrderByDescending(p => p.Combined.CostUsd)],
            Agents = agents,
            Coverage = new HistoryCoverage { EarliestDate = daily[0].Date, LatestDate = daily[^1].Date },
            // All agents has no rate card of its own, so no note about one.
            PricingLastVerified = combined ? null : daily[0].Date,
            ModelRates = models.ToDictionary(m => m, _ => new ModelRateInfo(new ModelRate(3, 3.75, 6, 0.3, 15), RateSource.Card, null, true), StringComparer.Ordinal),
        };
    }

    private static List<AgentShare> Shares() => [.. Agents.Select(a => new AgentShare { Provider = a.Agent })];

    /// <summary>Adds a day to each agent's share of it.</summary>
    private static void Split(List<AgentShare>? shares, string date, UsageCell day)
    {
        if (shares is null) return;
        foreach (var (share, (_, part)) in shares.Zip(Agents))
        {
            share.Combined.CostUsd += day.CostUsd * part;
            share.Combined.TotalTokens += (long)(day.TotalTokens * part);
            share.DailyCost[date] = day.CostUsd * part;
            share.DailyTokens[date] = (long)(day.TotalTokens * part);
        }
    }

    private static UsageCell Cell(double scale) => new()
    {
        // Every hour known, or By time of day has no day to draw.
        RuntimeByHour = [.. Enumerable.Repeat(900 * scale / 24, 24)],
        Input = (long)(20_000 * scale), Output = (long)(8_000 * scale), CacheRead = (long)(400_000 * scale),
        TotalTokens = (long)(428_000 * scale), CostUsd = 1.5 * scale, Messages = (long)(20 * scale), RuntimeSeconds = 900 * scale,
    };

    private static void Add(Dictionary<string, UsageCell> perModel, string model, UsageCell cell)
    {
        if (!perModel.TryGetValue(model, out var sum)) perModel[model] = sum = new UsageCell();
        sum.AddCell(cell);
    }

    private static SessionRecord Record(string projectId, DateOnly today) => new()
    {
        SessionId = "session", ProjectId = projectId, ProjectName = "Project name", Date = Dates.ToKey(today),
        TotalTokens = 2_000_000, RuntimeSeconds = 7200, CostUsd = 40,
    };
}
