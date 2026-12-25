using UsageCore.Config;
using UsageCore.History;
using UsageCore.Model;
using UsageCore.Parsing;

namespace UsageCore;

/// <summary>The one entry point the app and the CLI use: parse, then archive.</summary>
public static class UsageService
{
    /// <summary>
    /// Parses an agent's transcripts and rebuilds the result from the archive.
    /// Recomputed every time: no report is ever cached, because a stale one
    /// shows numbers that were true a minute ago. What is kept is what each
    /// transcript said, so that only the changed ones are read again
    /// (TranscriptCache); without the archive every file is read, which is the
    /// parse to check a parser change with.
    /// </summary>
    /// <remarks>
    /// Prices with the rate card plus the user's own rates (ModelSettings), and
    /// prices the archive's stored days at the same rates - so a rate set in the
    /// app reaches every day, not only the ones still on disk. Then says where
    /// each model's rate came from, for the Model prices table.
    /// Projects are merged and named by <c>projects.json</c> plus what was set
    /// from the Projects page (ProjectSettings), on the archive's days as well.
    /// </remarks>
    public static UsageReport Load(ProviderId provider, bool useArchive = true)
    {
        if (provider == ProviderId.Combined) throw new ArgumentException("The combined report is merged from the agents' reports, not parsed.", nameof(provider));
        var card = AppConfig.LoadPricing(provider);
        var custom = ModelSettings.Load(provider).Pricing;
        var pricing = ModelSettings.WithCustomRates(card, custom);
        var projects = ProjectSettings.LoadEffective(provider);
        var options = new ParseOptions { Pricing = pricing, ProjectConfig = projects, CacheFile = useArchive ? AppPaths.TranscriptCacheFile(provider) : null };
        var parsed = provider switch
        {
            ProviderId.Claude => ClaudeParser.Parse(options),
            ProviderId.Codex => CodexParser.Parse(options),
            ProviderId.Antigravity => AntigravityParser.Parse(options),
            _ => throw new ArgumentOutOfRangeException(nameof(provider)),
        };
        var report = useArchive ? HistoryArchive.WithHistory(parsed, pricing: pricing, projectConfig: projects) : parsed;
        report.ModelRates = ModelSettings.DescribeRates(card, custom, report.Global.PerModel.Keys,
            Dates.LocalDate(report.GeneratedAt.ToUnixTimeMilliseconds(), report.Settings.LocalUtcOffsetHours));
        return report;
    }
}
