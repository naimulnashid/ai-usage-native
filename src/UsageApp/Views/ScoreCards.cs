using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsageApp.Controls;
using UsageApp.Theme;
using UsageCore;
using UsageCore.Model;
using UsageCore.View;

namespace UsageApp.Views;

/// <summary>
/// Activity at a glance: twelve cards, read as three rows of four - what was
/// run, what it consumed, when. Four FIXED columns stepping 4 to 2 to 1, never
/// auto-fit, because a count that drifts with the window scrambles the rows.
/// </summary>
public static class ScoreCards
{
    /// <param name="Icon">One of <see cref="LineIcon"/>'s.</param>
    /// <param name="Tip">What the figure counts, where its label and line do not say it. Shown on hover, never behind an info icon (rulebook: components, "Score card").</param>
    /// <param name="Opens">The project the card names, which it links to (rulebook: ui, "Everything that names a thing links to it").</param>
    private sealed record Card(string Label, string Icon, UIElement Value, string? Sub, bool ClipSub = false, string? Tip = null, SessionRecord? Opens = null);

    /// <summary>Cards shown without the third, "when" row: what was run, and what it consumed.</summary>
    public const int WithoutWhen = 8;

    /// <param name="showWhen">
    /// The third row - active days, both streaks, peak hour. The project page
    /// leaves it out; the overview shows all three rows.
    /// </param>
    /// <param name="openProject">
    /// Opens a project: Longest chat and Peak tokens link to theirs. Null on a
    /// project page, where it would be the page itself. Top model has no page
    /// to link to.
    /// </param>
    public static FitGrid Build(ProviderMeta meta, ActivityStats activity, UsageCell combined, bool showWhen = true, Action<string>? openProject = null)
    {
        var written = combined.CacheWrite5m + combined.CacheWrite1h;
        var cachedTotal = combined.CacheRead + written;
        var messagesLabel = char.ToUpperInvariant(meta.MessageNoun[0]) + meta.MessageNoun[1..];

        // "Aug 11 · My App": date first, because this line is clipped rather
        // than wrapped, and a long project name should lose its tail, not the date.
        string RecordSub(SessionRecord? record)
        {
            if (record is null) return "nothing recorded yet";
            var parts = new List<string>();
            if (record.Date is { } date) parts.Add(Format.DateShort(date));
            parts.Add(record.ProjectName);
            if (record.IsSubagent) parts.Add(meta.SubagentNoun);
            return string.Join(" · ", parts);
        }

        TextBlock Count(double value, Func<double, string> format) =>
            CountUp.Apply(Ui.Text("", TextStyle.Stat, 640, OnyxTheme.TextBrush, -0.022, numeric: true), value, format);

        UIElement TopModel()
        {
            if (activity.FavoriteModel is not { } model) return Ui.Text("—", TextStyle.Stat, 640);
            // A Grid, not a horizontal StackPanel: a StackPanel measures its
            // children at infinite width, so a long name was cut off mid-letter
            // instead of ellipsised ("GPT-5.6 So"). The name shrinks to fit, as
            // the headline figure does, down to H2; past that it ellipsises.
            var name = Format.Model(model);
            var panel = new Grid { ColumnSpacing = 10 };
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var swatch = Ui.Swatch(AgentTheme.ModelColor(model));
            swatch.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(swatch);
            var text = Ui.Text(name, TextStyle.Stat, 640, AgentTheme.ModelBrush(model), -0.022);
            text.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(text, 1);
            Ui.SetTip(text, name);
            panel.Children.Add(text);
            // The card keeps the height of its neighbours when the name shrinks.
            var probe = Ui.Text("Ag", TextStyle.Stat, 640);
            probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            panel.MinHeight = probe.DesiredSize.Height;
            panel.SizeChanged += (_, e) =>
            {
                var fit = (e.NewSize.Width - 21) / (name.Length * 0.6);
                text.FontSize = Math.Max(OnyxText.Size(TextStyle.H2), Math.Min(OnyxText.Size(TextStyle.Stat), fit));
            };
            return panel;
        }

        var peak = activity.PeakSession;
        Card[] cards =
        [
            // Row 1: what was run
            new("Sessions", LineIcon.SquareTerminal, Count(activity.Sessions, Format.Count),
                $"{Format.Count(activity.Sessions - activity.SubagentSessions)} top-level · {Format.Count(activity.SubagentSessions)} {meta.SubagentNoun}", Tip: meta.SessionTip),
            new(messagesLabel, LineIcon.MessageSquare, Count(activity.Messages, Format.Count), "de-duplicated API calls", Tip: meta.MessageTip),
            new("Longest chat", LineIcon.Hourglass,
                activity.LongestSession is { } longest ? Count(longest.RuntimeSeconds, Format.Duration) : Ui.Text("—", TextStyle.Stat, 640),
                RecordSub(activity.LongestSession), ClipSub: true,
                Tip: $"The most active time in one chat, leaving out gaps longer than the idle cutoff. Its {meta.SubagentNoun} threads run alongside it, so their time is not added.",
                Opens: activity.LongestSession),
            new("Top model", LineIcon.Cpu, TopModel(), "by total tokens"),

            // Row 2: what it consumed
            new("Input tokens", LineIcon.ArrowDownToLine, Count(combined.Input, Format.Tokens), "uncached prompt",
                Tip: "Prompt tokens charged at the full input rate. The rest of the prompt is under Cached tokens."),
            new("Output tokens", LineIcon.ArrowUpFromLine, Count(combined.Output, Format.Tokens),
                meta.HasReasoningTokens ? $"incl. {Format.Tokens(combined.Reasoning ?? 0)} reasoning" : "generated"),
            new("Cached tokens", LineIcon.Database, Count(cachedTotal, Format.Tokens),
                meta.HasCacheWrites ? $"{Format.Tokens(combined.CacheRead)} read · {Format.Tokens(written)} written" : "prompt served from cache",
                Tip: meta.CacheTip),
            new("Peak tokens", LineIcon.Mountain,
                peak is not null ? Count(peak.TotalTokens, Format.Tokens) : Ui.Text("—", TextStyle.Stat, 640),
                RecordSub(peak), ClipSub: true,
                Tip: peak is not null
                    ? $"The heaviest single chat, costing {Format.Usd(peak.CostUsd)}"
                      + (peak.SubagentThreads > 0 ? $" with its {Format.Count(peak.SubagentThreads)} {meta.SubagentNoun} {(peak.SubagentThreads == 1 ? "thread" : "threads")}" : "")
                      + ". Only chats whose transcripts are still on disk are compared."
                    : null,
                Opens: peak),

            // Row 3: when
            new("Active days", LineIcon.CalendarDays, Count(activity.ActiveDays, Format.Count), "days with any usage"),
            new("Current streak", LineIcon.Flame, Count(activity.CurrentStreakDays, v => $"{Math.Round(v)}d"), "consecutive days"),
            new("Longest streak", LineIcon.Trophy, Count(activity.LongestStreakDays, v => $"{Math.Round(v)}d"), "consecutive days"),
            new("Peak hour", LineIcon.Clock, Ui.Text(Format.Hour(activity.PeakHour), TextStyle.Stat, 640, numeric: true), $"most {meta.MessageNoun}"),
        ];

        // Container steps, as the original's container query: a card falls
        // under ~210px, and starts wrapping its own label, below these widths.
        // Rows of four, so dropping the last row keeps the other two whole.
        if (!showWhen) cards = cards[..WithoutWhen];
        var grid = new FitGrid(width => width > 900 ? 4 : width > 450 ? 2 : 1) { Gap = 14, Margin = new Thickness(0, 0, 0, 26) };
        for (var i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            var stack = new StackPanel();
            var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Margin = new Thickness(0, 0, 0, 7) };
            label.Children.Add(LineIcon.Of(card.Icon, OnyxTheme.TextFaintBrush));
            var name = Ui.Text(card.Label, TextStyle.Small, 500, OnyxTheme.TextFaintBrush);
            label.Children.Add(name);
            stack.Children.Add(label);
            stack.Children.Add(card.Value);
            if (card.Sub is not null)
            {
                var sub = Ui.Text(card.Sub, TextStyle.Caption, 400, OnyxTheme.TextFaintBrush);
                sub.Margin = new Thickness(0, 5, 0, 0);
                if (card.ClipSub) Ui.SetTip(sub, card.Sub);
                stack.Children.Add(sub);
            }
            var border = Ui.Card(stack, new Thickness(20, 18, 20, 18), hover: true);
            if (card.Tip is { } tip)
            {
                Ui.SetTip(border, tip);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(name, tip);
            }
            if (card.Opens is { } record && openProject is not null)
            {
                Ui.Clickable(border, $"{card.Label}: open {record.ProjectName}", () => openProject(record.ProjectId));
                // Text as wide as itself: the card's blank space shows the hand,
                // the text the I-beam (it stays selectable; owner, 2026-12-18).
                foreach (var child in stack.Children.OfType<FrameworkElement>()) child.HorizontalAlignment = HorizontalAlignment.Left;
            }
            Ui.Rise(border, i * 35);
            grid.Children.Add(border);
        }
        return grid;
    }
}
