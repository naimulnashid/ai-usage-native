using UsageCore.View;

namespace UsageApp.Charting;

/// <summary>
/// One band of a stacked daily chart: a project or an agent, or the summed
/// remainder, which alone has no colour of its own.
/// </summary>
public sealed record ProjectSeries(string? Id, string Name, string? Color, double[] Values, int Projects)
{
    public bool Remainder => Color is null;
}

/// <summary>
/// Daily spend or tokens stacked by project or by agent, drawn by Onyx's
/// <see cref="StackedChart"/>. The bands are the app's own: a hidden project
/// still counts, so it always folds into the remainder, which
/// <see cref="Charts.StackDays"/> has no notion of. Every day in the range is
/// recorded; an idle one is a zero.
/// </summary>
public static class ProjectStack
{
    public static StackedChart Chart(IReadOnlyList<string> dates, IReadOnlyList<ProjectSeries> series, bool tokens, bool animate = true)
    {
        var bands = series.Select((s, i) => new StackSeries($"s{i}", s.Id ?? Charts.OthersId, s.Name, s.Color, s.Values.Sum(), s.Remainder, s.Projects)).ToList();
        var days = dates.Select((date, d) =>
        {
            var values = bands.Select((b, i) => (b.Key, Value: series[i].Values[d])).ToDictionary(x => x.Key, x => x.Value);
            return new StackDay(date, true, values.Values.Sum(), values);
        }).ToList();
        return new StackedChart(bands, days, tokens ? Format.Tokens : v => Format.Usd(v), Format.DateLong, tokens ? Format.TokensTick : Format.UsdTick, Format.DateShort, height: 300, animate: animate);
    }
}
