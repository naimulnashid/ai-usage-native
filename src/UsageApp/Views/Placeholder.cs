using UsageCore.Model;
using UsageCore.Parsing;

namespace UsageApp.Views;

/// <summary>
/// Stand-in data for a page's skeleton: the page is built from it and then
/// turned into shapes (<see cref="Skeleton.Apply"/>), so the skeleton has the
/// page's own sections, headings and heights and nothing moves when the real
/// numbers land. The figures are never shown, only their shapes.
/// </summary>
public static class Placeholder
{
    private const int Days = 30;

    /// <summary>Development only: every page shows its skeleton, so it can be captured beside the page.</summary>
    private static readonly bool Forced = Environment.GetEnvironmentVariable("AIUSAGE_DEBUG_SKELETON") == "1";

    /// <summary>The real report, or null while there is none or while skeletons are forced.</summary>
    public static UsageReport? Real(UsageReport? report) => Forced ? null : report;
    private static readonly string[] Models = ["model-a", "model-b", "model-c"];

    /// <summary>A month of activity across six projects; <paramref name="projectId"/> is one of them.</summary>
    public static UsageReport Report(ProviderId provider, string? projectId = null)
    {
        var now = DateTimeOffset.Now;
        var offset = TimeZoneInfo.Local.GetUtcOffset(now).TotalHours;
        var today = Dates.ToDate(Dates.LocalDate(now.ToUnixTimeMilliseconds(), offset));
        var ids = new List<string> { projectId ?? "project-1" };
        for (var i = 2; ids.Count < 6; i++) ids.Add($"project-{i}");

        var projects = ids.Select((id, p) => new ProjectSummary { Id = id, Name = "Project name", Daily = [] }).ToList();
        var daily = new List<DailyEntry>();
        var global = new UsageBucket();
        for (var d = Days - 1; d >= 0; d--)
        {
            var date = Dates.ToKey(today.AddDays(-d));
            var day = new DailyEntry { Date = date };
            for (var p = 0; p < projects.Count; p++)
            {
                var entry = new DailyEntry { Date = date };
                for (var m = 0; m < Models.Length; m++)
                {
                    var cell = Cell(1 + (d * 7 + p * 3 + m * 5) % 11 / (p + 1.0));
                    Add(entry.PerModel, Models[m], cell);
                    entry.Combined.AddCell(cell);
                    Add(day.PerModel, Models[m], cell);
                    day.Combined.AddCell(cell);
                    Add(global.PerModel, Models[m], cell);
                    global.Combined.AddCell(cell);
                    Add(projects[p].PerModel, Models[m], cell);
                    projects[p].Combined.AddCell(cell);
                }
                projects[p].Daily.Add(entry);
            }
            daily.Add(day);
        }

        var activity = new ActivityStats
        {
            Sessions = 120, Messages = 4000, TotalTokens = global.Combined.TotalTokens, ActiveDays = Days,
            CurrentStreakDays = Days, LongestStreakDays = Days, PeakHour = 15, FavoriteModel = Models[0],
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
        };
    }

    private static UsageCell Cell(double scale) => new()
    {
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
