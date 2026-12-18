using Microsoft.UI.Xaml;
using UsageApp.State;

namespace UsageApp.Views;

public enum PageKind
{
    Overview,
    Projects,
    Project,
    Activity,
}

/// <param name="Tokens">On the Activity page: the heat map by tokens rather than spend.</param>
/// <param name="Prices">On the overview: open scrolled to Model prices.</param>
public sealed record Route(PageKind Kind, string? ProjectId = null, bool Tokens = false, bool Prices = false);

/// <summary>What every page needs from the shell.</summary>
public sealed class PageContext
{
    public required AppState State { get; init; }
    public required LogoStore Logos { get; init; }
    public required ProjectColorStore Colors { get; init; }
    public required Action<Route> Navigate { get; init; }

    /// <summary>Rebuilds the current page in place, keeping the scroll position.</summary>
    public required Action Redraw { get; init; }

    /// <summary>Scrolls the page so the element sits at the top of the view (a jump link).</summary>
    public required Action<FrameworkElement> ScrollTo { get; init; }
    public required Window Window { get; init; }

    /// <summary>The app's own preferences (app-settings.json), for a page that remembers a view.</summary>
    public required UiSettings Prefs { get; init; }
}

/// <summary>A page builds its whole tree from the current report, and rebuilds on change.</summary>
public interface IPage
{
    UIElement Build();

    /// <summary>Where the page's "←" link and the Backspace key go; null on a top-level page.</summary>
    Route? Back => null;

    /// <summary>The page's search box, which "/" focuses; null where there is none.</summary>
    Microsoft.UI.Xaml.Controls.Control? Search => null;
}
