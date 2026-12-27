using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using UsageApp.Theme;

namespace UsageApp.Controls;

/// <summary>
/// A sidebar's width and how it folds to its icons and back (rulebook:
/// components, "Sidebar"). The app builds the bar and its rows; this moves them.
/// </summary>
/// <remarks>
/// <para>Three things make it smooth, and an app that leaves one out feels
/// jarring:</para>
/// <para><b>The page is laid out once.</b> Its frame keeps its width while the
/// bar moves, and takes the new one when it stops. Laid out on every frame, the
/// charts turned 220 ms of motion into four or five frames.</para>
/// <para><b>The icons stay where they are.</b> A row is left-aligned with the
/// same padding in both states, so that its icon is already centred in the
/// folded bar. Nothing is re-aligned and no row is built again.</para>
/// <para><b>The words fade, and their height goes with the width</b>, so a row
/// of two lines does not jump when they leave.</para>
/// </remarks>
public sealed class OnyxSidebar
{
    // The tokens dur-slow and ease.
    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(250);
    // The words are gone before the bar's edge reaches them.
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(90);

    private readonly FrameworkElement _bar;
    private readonly ScrollViewer _scroller;
    private readonly FrameworkElement _frame;
    private readonly double _foldedWidth;
    private readonly List<FrameworkElement> _words = [];
    private readonly List<FrameworkElement> _marks = [];
    private Storyboard? _story;

    /// <param name="bar">The sidebar, in an Auto column.</param>
    /// <param name="scroller">The page's scroller, beside it.</param>
    /// <param name="frame">The scroller's content, aligned left. Its width is set here and nowhere else.</param>
    /// <param name="foldedWidth">Only for a bar whose icons are larger than the token allows for.</param>
    public OnyxSidebar(FrameworkElement bar, ScrollViewer scroller, FrameworkElement frame, bool folded, double foldedWidth = OnyxMetrics.SideWCollapsed)
    {
        (_bar, _scroller, _frame, _foldedWidth, Folded) = (bar, scroller, frame, foldedWidth, folded);
        bar.Width = Target;
        scroller.SizeChanged += (_, e) =>
        {
            if (_story is null) frame.Width = e.NewSize.Width;
        };
    }

    public bool Folded { get; private set; }

    private double Target => Folded ? _foldedWidth : OnyxMetrics.SideW;

    /// <summary>Something shown only while the bar is open: a row's name, a heading.</summary>
    public T Words<T>(T element) where T : FrameworkElement
    {
        _words.Add(element);
        Rest(element, !Folded);
        return element;
    }

    /// <summary>Something shown only while it is folded: a warning on the icon's corner. It must take no room of its own.</summary>
    public T FoldedMark<T>(T element) where T : FrameworkElement
    {
        _marks.Add(element);
        Rest(element, Folded);
        return element;
    }

    /// <summary>Forgets the rows, before the app builds them again.</summary>
    public void Clear()
    {
        _words.Clear();
        _marks.Clear();
    }

    /// <param name="animate">True for the hamburger, false when the window's width decided it.</param>
    public void Fold(bool folded, bool animate = true)
    {
        if (folded == Folded) return;
        // A press in mid-motion turns round from where things are.
        var width = _bar.ActualWidth;
        var heights = _words.ToDictionary(w => w, w => w.Visibility == Visibility.Visible ? w.ActualHeight : 0);
        var opacities = _words.ToDictionary(w => w, w => w.Visibility == Visibility.Visible ? w.Opacity : 0);
        _story?.Stop();
        _story = null;
        Folded = folded;

        if (!animate || !OnyxMotion.Enabled || width <= 0 || _bar.Visibility != Visibility.Visible)
        {
            Settle();
            return;
        }

        var story = new Storyboard();
        _bar.Width = width;
        Add(story, _bar, "Width", width, Target, Slow, dependent: true);
        foreach (var words in _words)
        {
            var natural = Natural(words);
            var (from, to) = folded ? (heights[words], 0.0) : (heights[words], natural);
            words.Height = from;
            words.Opacity = opacities[words];
            Add(story, words, "Height", from, to, Slow, dependent: true);
            Add(story, words, "Opacity", opacities[words], folded ? 0 : 1, folded ? Fade : Slow, dependent: false);
        }
        // A mark goes at once when the bar opens, and comes when it has closed.
        foreach (var mark in _marks) Rest(mark, false);

        _story = story;
        story.Completed += (_, _) =>
        {
            // Turned round, or built again, since.
            if (_story != story) return;
            story.Stop();
            _story = null;
            Settle();
        };
        story.Begin();
    }

    /// <summary>Everything as it is between two moves, and the page laid out for it.</summary>
    private void Settle()
    {
        _bar.Width = Target;
        foreach (var words in _words) Rest(words, !Folded);
        foreach (var mark in _marks) Rest(mark, Folded);
        // The scroller's own width follows the bar's, a layout pass later; its SizeChanged sets the frame.
        // At the end of a move the bar is already there, so nothing changes size and it is set here.
        if (_scroller.ActualWidth > 0) _frame.Width = _scroller.ActualWidth;
    }

    private static void Rest(FrameworkElement element, bool shown)
    {
        element.Height = double.NaN;
        element.Opacity = 1;
        element.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The height it takes when nothing holds it, without its margin.</summary>
    private static double Natural(FrameworkElement element)
    {
        element.Visibility = Visibility.Visible;
        element.Height = double.NaN;
        element.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Max(0, element.DesiredSize.Height - element.Margin.Top - element.Margin.Bottom);
    }

    private static void Add(Storyboard story, DependencyObject target, string property, double from, double to, TimeSpan time, bool dependent)
    {
        var frames = new DoubleAnimationUsingKeyFrames { EnableDependentAnimation = dependent };
        frames.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.Zero), Value = from });
        frames.KeyFrames.Add(new SplineDoubleKeyFrame
        {
            KeyTime = KeyTime.FromTimeSpan(time),
            Value = to,
            KeySpline = new KeySpline { ControlPoint1 = new(0.22, 0.9), ControlPoint2 = new(0.3, 1) },
        });
        Storyboard.SetTarget(frames, target);
        Storyboard.SetTargetProperty(frames, property);
        story.Children.Add(frames);
    }
}
