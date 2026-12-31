using System.Numerics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI;

namespace UsageApp.Theme;

/// <summary>
/// Element builders for the design system. The pages are assembled in code from
/// these, so every card, label and panel head comes out of one definition -
/// the same role the original's shared CSS classes played.
/// </summary>
public static class Ui
{
    public const double Radius = OnyxMetrics.Radius;
    public const double RadiusSmall = OnyxMetrics.RadiusSm;

    /* ---------------------------------------------------------------- Text */

    /// <summary>
    /// Text in one of Onyx's type styles (<see cref="OnyxText"/>), and in no
    /// other size. <paramref name="spacing"/> tightens a heading or a figure,
    /// in em. Text is selectable and copyable, as it was in the browser;
    /// labels on controls are not (see <see cref="NoSelect"/>): dragging there
    /// should press the control, not start a selection.
    /// </summary>
    public static TextBlock Text(
        string text,
        TextStyle style = TextStyle.Small,
        int weight = 400,
        Brush? brush = null,
        double spacing = 0,
        bool numeric = false,
        bool wrap = false,
        bool selectable = true)
    {
        var block = OnyxText.Of(text, style, brush, weight, numeric, selectable, wrap);
        if (spacing != 0) block.CharacterSpacing = (int)Math.Round(spacing * 1000);
        block.IsTextScaleFactorEnabled = true;
        return block;
    }

    /// <summary>The uppercase label style: section titles, headline labels, table heads.</summary>
    public static TextBlock Caps(string text, Brush? brush = null) =>
        Text(text, TextStyle.Label, 600, brush ?? OnyxTheme.TextFaintBrush);

    public static TextBlock Mono(string text, Brush? brush = null) =>
        Text(text, TextStyle.Mono, 400, brush ?? OnyxTheme.TextDimBrush);

    /// <summary>A paragraph that wraps, with inline <c>code</c> runs marked by backticks.</summary>
    public static TextBlock Paragraph(string text, Brush? brush = null, TextStyle style = TextStyle.Small)
    {
        var size = OnyxText.Size(style);
        var block = Text("", style, 400, brush ?? OnyxTheme.TextFaintBrush, wrap: true);
        block.Text = null;
        var parts = text.Split('`');
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            var run = new Run { Text = parts[i] };
            if (i % 2 == 1)
            {
                run.FontFamily = OnyxFonts.Mono;
                run.FontSize = OnyxText.Size(TextStyle.Mono);
            }
            block.Inlines.Add(run);
        }
        block.LineHeight = size * 1.55;
        return block;
    }

    /* --------------------------------------------------------------- Cards */

    public static Border Card(UIElement child, Thickness padding, bool hover = false)
    {
        var card = new Border
        {
            Background = OnyxTheme.SurfaceBrush,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Radius),
            Padding = padding,
            Child = child,
        };
        if (hover) HoverLift(card);
        Elevate(card, hover ? 40 : 24);
        return card;
    }

    /// <summary>
    /// What the cards' shadows fall on: a plain surface behind the page's
    /// scroller, set by the shell. A ThemeShadow in a WinUI 3 window draws
    /// NOTHING without a receiver - measured, the light theme's cards came out
    /// flat - and a receiver may not be an ancestor of the element casting onto
    /// it, which is why this is a sibling behind the page rather than the page.
    /// </summary>
    public static UIElement? ShadowReceiver { get; set; }

    /// <summary>Resting elevation in the light theme: enough shadow to lift a white card off the grey page.</summary>
    private const float RestZ = 8;

    /// <summary>
    /// The light theme's shadows: every card rests slightly raised, and rises
    /// further under the pointer - <paramref name="hoverZ"/>, higher for a card
    /// that is a link than for a panel. A black shadow on black is invisible, so
    /// the dark theme keeps to borders and this does nothing there.
    /// </summary>
    /// <remarks>
    /// ThemeShadow draws from Translation.Z. The Z is set outright rather than
    /// through a TranslationTransition: WinUI refuses a TranslationTransition on
    /// an element that also has a RenderTransform, which the rise-in and the
    /// hover lift use.
    /// </remarks>
    public static void Elevate(UIElement card, float hoverZ)
    {
        if (!OnyxTheme.IsLight) return;
        var shadow = new ThemeShadow();
        if (ShadowReceiver is { } receiver) shadow.Receivers.Add(receiver);
        card.Shadow = shadow;
        card.Translation = new Vector3(0, 0, RestZ);
        card.PointerEntered += (_, _) => card.Translation = new Vector3(0, 0, hoverZ);
        card.PointerExited += (_, _) => card.Translation = new Vector3(0, 0, RestZ);
    }

    /// <summary>
    /// The card hover: the border brightens and the card lifts 2px, both eased.
    /// Translation rather than a margin change, so nothing around it reflows.
    /// </summary>
    public static void HoverLift(Border card, double lift = 2)
    {
        // The same TranslateTransform the entry animation uses: WinUI refuses a
        // RenderTransform on an element that also has a TranslationTransition.
        card.PointerEntered += (_, _) =>
        {
            card.BorderBrush = OnyxTheme.BorderStrongBrush;
            Slide(card, -lift, 200);
        };
        card.PointerExited += (_, _) =>
        {
            card.BorderBrush = RestBorder(card);
            Slide(card, 0, 200);
        };
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Border, Brush> RestBorders = new();

    /// <summary>
    /// A card's border at rest when it is not the usual one (a hidden project's
    /// brighter edge). Hover and drag hand the border back to this, not to
    /// <see cref="OnyxTheme.BorderBrush"/>, which wiped the mark on first hover.
    /// </summary>
    public static void SetRestBorder(Border card, Brush brush)
    {
        RestBorders.AddOrUpdate(card, brush);
        card.BorderBrush = brush;
    }

    public static Brush RestBorder(Border card) =>
        RestBorders.TryGetValue(card, out var brush) ? brush : OnyxTheme.BorderBrush;

    private static TranslateTransform Transform(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform existing) return existing;
        var transform = new TranslateTransform();
        element.RenderTransform = transform;
        return transform;
    }

    private static void Slide(UIElement element, double to, int ms)
    {
        if (!OnyxMotion.Enabled)
        {
            Transform(element).Y = to;
            return;
        }
        var story = new Storyboard();
        var anim = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 },
        };
        Storyboard.SetTarget(anim, Transform(element));
        Storyboard.SetTargetProperty(anim, "Y");
        story.Children.Add(anim);
        story.Begin();
    }

    /// <summary>The section heading between groups of panels.</summary>
    public static TextBlock SectionTitle(string text)
    {
        var title = Caps(text);
        title.Margin = new Thickness(0, 40, 0, 18);
        return title;
    }

    /// <summary>
    /// A panel: title, optional subtitle, optional control on the right, then
    /// the body. The head wraps the control under the title only when there is
    /// genuinely no room for both.
    /// </summary>
    public static Border Panel(string title, string? subtitle, UIElement? right, UIElement body, bool titleIsPage = false)
    {
        var head = new Grid { ColumnSpacing = 18, Margin = new Thickness(0, 0, 0, 22) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titles = new StackPanel();
        var titleBlock = Text(title, TextStyle.H2, 620, spacing: -0.015);
        if (titleIsPage) Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(titleBlock, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        else Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(titleBlock, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        titles.Children.Add(titleBlock);
        if (subtitle is not null)
        {
            var sub = Paragraph(subtitle);
            sub.Margin = new Thickness(0, 5, 0, 0);
            titles.Children.Add(sub);
        }
        head.Children.Add(titles);
        if (right is FrameworkElement r)
        {
            Grid.SetColumn(r, 1);
            r.VerticalAlignment = VerticalAlignment.Top;
            head.Children.Add(r);
            head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var (margin, side) = (r.Margin, r.HorizontalAlignment);
            double titleWidth = 0, controlWidth = 0;
            var under = false;
            head.SizeChanged += (_, e) =>
            {
                if (e.NewSize.Width == e.PreviousSize.Width) return;
                if (titleWidth == 0)
                {
                    var probe = Text(title, TextStyle.H2, 620, spacing: -0.015);
                    probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                    titleWidth = probe.DesiredSize.Width;
                }
                // Beside the title it has all the width it asks for; under it, no more than the card's.
                if (!under) controlWidth = r.DesiredSize.Width;
                under = titleWidth + head.ColumnSpacing + controlWidth > e.NewSize.Width;
                Grid.SetColumnSpan(titles, under ? 2 : 1);
                Grid.SetRow(r, under ? 1 : 0);
                Grid.SetColumn(r, under ? 0 : 1);
                Grid.SetColumnSpan(r, under ? 2 : 1);
                r.HorizontalAlignment = under ? HorizontalAlignment.Left : side;
                r.Margin = under ? new Thickness(margin.Left, margin.Top + 14, margin.Right, margin.Bottom) : margin;
            };
        }

        var stack = new StackPanel();
        stack.Children.Add(head);
        stack.Children.Add(body);
        var card = Card(stack, new Thickness(28, 26, 28, 20));
        card.Margin = new Thickness(0, 0, 0, 22);
        return card;
    }

    /* --------------------------------------------------------------- Small */

    public static Border Swatch(Color color, double size = 11, double radius = 3) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(radius),
        Background = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>
    /// Makes a border a pill: its radius half its measured height. WinUI does
    /// not clamp an oversized radius the way CSS clamps 999px, so Onyx's
    /// <c>radius-pill</c> would draw an ellipse.
    /// </summary>
    public static Border PillShape(Border border)
    {
        border.SizeChanged += (_, e) => border.CornerRadius = new CornerRadius(e.NewSize.Height / 2);
        return border;
    }

    public static Border Pill(string text, Brush foreground, Brush border, Brush? background = null) => PillShape(new Border
    {
        Padding = new Thickness(8, 1, 8, 2),
        BorderBrush = border,
        BorderThickness = new Thickness(1),
        Background = background ?? OnyxTheme.TransparentBrush,
        VerticalAlignment = VerticalAlignment.Center,
        Child = Text(text, TextStyle.Label, 700, foreground),
    });

    public static Border UnpricedPill() =>
        Pill("Unpriced", OnyxTheme.DangerBrush, OnyxTheme.DangerBrush, OnyxTheme.DangerDimBrush);

    /// <summary>
    /// The "i" that explains a figure: a real, focusable button whose tooltip
    /// carries the text, and whose accessible name and description say it too.
    /// </summary>
    public static Button InfoTip(string label, string text)
    {
        var glyph = Text("i", TextStyle.Caption, 700, OnyxTheme.TextFaintBrush, selectable: false);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        var button = new Button
        {
            Width = 17,
            Height = 17,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8.5),
            Content = glyph,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
        OnyxCursor.Hand(button);
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.TransparentBrush;
        button.Resources["ButtonBackgroundPressed"] = OnyxTheme.TransparentBrush;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        button.Resources["ButtonBorderBrushPressed"] = OnyxTheme.AccentBrush;
        button.PointerEntered += (_, _) => glyph.Foreground = OnyxTheme.AccentBrush;
        button.PointerExited += (_, _) => glyph.Foreground = OnyxTheme.TextFaintBrush;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetFullDescription(button, text);
        ToolTipService.SetToolTip(button, TipContent(text));
        ToolTipService.SetPlacement(button, PlacementMode.Bottom);
        return button;
    }

    /// <summary>A tooltip body in the explainer style: 290px wide, muted text.</summary>
    public static ToolTip TipContent(string text)
    {
        var block = Text(text, TextStyle.Caption, 400, OnyxTheme.TextDimBrush, wrap: true);
        block.LineHeight = 20;
        return new ToolTip
        {
            Content = block,
            MaxWidth = 320,
            Background = OnyxTheme.PopoverBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(RadiusSmall),
            Padding = new Thickness(13, 11, 13, 11),
        };
    }

    /// <summary>A text-only tooltip for things like a clipped label.</summary>
    public static void SetTip(FrameworkElement element, string text) =>
        ToolTipService.SetToolTip(element, TipContent(text));

    /// <summary>Turns text selection off throughout a control's content.</summary>
    public static T NoSelect<T>(T content) where T : class
    {
        switch (content)
        {
            case TextBlock block:
                block.IsTextSelectionEnabled = false;
                break;
            case Panel panel:
                foreach (var child in panel.Children) NoSelect(child);
                break;
            case Border border when border.Child is not null:
                NoSelect(border.Child);
                break;
            case ContentControl control when control.Content is not null:
                NoSelect(control.Content);
                break;
        }
        return content;
    }

    /* ------------------------------------------------------------ Buttons */

    /// <summary>
    /// The hover fill laid over a ground, as one solid colour: for a control
    /// with a fill of its own, and for the caption buttons, whose hover
    /// colour Windows draws without transparency.
    /// </summary>
    public static Color HoverOn(Color ground)
    {
        var hover = OnyxTheme.HoverFillBrush.Color;
        return OnyxTheme.Mix(ground, Color.FromArgb(255, hover.R, hover.G, hover.B), hover.A / 255.0);
    }

    /// <summary>
    /// <see cref="HoverOn"/> a surface, repainted with the theme. Shared, not
    /// made per button: the top bar's buttons outlive a theme switch, and one
    /// made in dark stayed black in light.
    /// </summary>
    private static readonly SolidColorBrush HoverOnSurfaceBrush = HoverOnSurface();

    private static SolidColorBrush HoverOnSurface()
    {
        var brush = new SolidColorBrush(HoverOn(OnyxTheme.SurfaceBrush.Color));
        OnyxTheme.Changed += () => brush.Color = HoverOn(OnyxTheme.SurfaceBrush.Color);
        return brush;
    }

    /// <summary>The outlined button. <paramref name="primary"/> is the accent one (Refresh).</summary>
    public static Button Button(object content, bool primary = false, Thickness? padding = null)
    {
        var button = new Button
        {
            Content = NoSelect(content),
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            FontWeight = OnyxFonts.Weight(570),
            Padding = padding ?? new Thickness(19, 10, 19, 10),
            CornerRadius = new CornerRadius(RadiusSmall),
            BorderThickness = new Thickness(1),
            Background = primary ? OnyxTheme.AccentDimBrush : OnyxTheme.SurfaceBrush,
            BorderBrush = primary ? OnyxTheme.AccentGlowBrush : OnyxTheme.BorderStrongBrush,
            Foreground = primary ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextBrush,
        };
        // Solid, over the button's own surface: a see-through fill would show a tinted card behind it.
        var hover = primary ? OnyxTheme.AccentFillBrush : HoverOnSurfaceBrush;
        button.Resources["ButtonBackgroundPointerOver"] = hover;
        button.Resources["ButtonBackgroundPressed"] = hover;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        button.Resources["ButtonBorderBrushPressed"] = OnyxTheme.AccentBrush;
        button.Resources["ButtonForegroundPointerOver"] = primary ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextBrush;
        button.Resources["ButtonForegroundPressed"] = primary ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextBrush;
        button.Resources["ButtonBackgroundDisabled"] = primary ? OnyxTheme.AccentDimBrush : OnyxTheme.SurfaceBrush;
        button.Resources["ButtonBorderBrushDisabled"] = primary ? OnyxTheme.AccentGlowBrush : OnyxTheme.BorderStrongBrush;
        button.Resources["ButtonForegroundDisabled"] = primary ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextDimBrush;
        button.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(180) };
        button.PointerEntered += (_, _) => { if (button.IsEnabled) button.Translation = new Vector3(0, -1, 0); };
        button.PointerExited += (_, _) => button.Translation = Vector3.Zero;
        OnyxCursor.Hand(button);
        return button;
    }

    /// <summary>
    /// Gives a drop-down's open list Onyx's hover, on the chosen row too, and
    /// the app's accent on the chosen row's marker. WinUI's own hover there is
    /// about 4%, no stronger than its shade on the chosen row, and its marker
    /// wears Windows' accent colour.
    /// </summary>
    public static ComboBox Options(ComboBox box)
    {
        foreach (var state in new[] { "PointerOver", "Pressed", "SelectedPointerOver", "SelectedPressed" })
            box.Resources[$"ComboBoxItemBackground{state}"] = OnyxTheme.HoverFillBrush;
        box.Resources["ComboBoxItemPillFillBrush"] = OnyxTheme.AccentBrush;
        return box;
    }

    /// <summary>
    /// Gives every item of a menu, submenus included, hover and press fills
    /// that follow the app's theme (see <see cref="OnyxTheme.HoverFillBrush"/>).
    /// Call once the items are added.
    /// </summary>
    public static MenuFlyout Menu(MenuFlyout flyout)
    {
        MenuItems(flyout.Items);
        return flyout;
    }

    /// <summary>The same fills for items added later (a submenu rebuilt on each opening).</summary>
    public static void MenuItems(IList<MenuFlyoutItemBase> items)
    {
        foreach (var item in items)
        {
            // Toggle and radio items read the Toggle keys; a submenu its own.
            foreach (var kind in new[] { "MenuFlyoutItem", "ToggleMenuFlyoutItem", "MenuFlyoutSubItem" })
            {
                item.Resources[$"{kind}BackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
                item.Resources[$"{kind}BackgroundPressed"] = OnyxTheme.HoverFillBrush;
            }
            item.Resources["MenuFlyoutSubItemBackgroundSubMenuOpened"] = OnyxTheme.HoverFillBrush;
            if (item is MenuFlyoutSubItem sub) MenuItems(sub.Items);
        }
    }

    /// <summary>A text link in the accent colour, like "Go to Model prices ↓".</summary>
    public static HyperlinkButton Link(string text, Action onClick, double size = 14.5, Brush? brush = null)
    {
        var link = new HyperlinkButton
        {
            Content = Text(text, TextStyle.Small, 400, brush ?? OnyxTheme.TextDimBrush, selectable: false),
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            Background = OnyxTheme.TransparentBrush,
        };
        link.Resources["HyperlinkButtonBackgroundPointerOver"] = OnyxTheme.TransparentBrush;
        link.Resources["HyperlinkButtonBackgroundPressed"] = OnyxTheme.TransparentBrush;
        link.Click += (_, _) => onClick();
        OnyxCursor.Hand(link);
        return link;
    }

    /// <summary>
    /// Makes an element a link: a tap anywhere on it, or Enter / Space with
    /// focus, runs <paramref name="open"/>. The tap is taken with
    /// handledEventsToo, because selectable text inside marks it handled.
    /// </summary>
    public static void Clickable(FrameworkElement element, string name, Action open)
    {
        element.AddHandler(UIElement.TappedEvent, new Microsoft.UI.Xaml.Input.TappedEventHandler((_, e) =>
        {
            // A button inside (an info tip) does its own thing, not the link's.
            for (var d = e.OriginalSource as DependencyObject; d is not null && d != element; d = VisualTreeHelper.GetParent(d))
                if (d is ButtonBase) return;
            open();
        }), handledEventsToo: true);
        OnyxCursor.Hand(element);
        element.IsTabStop = true;
        element.UseSystemFocusVisuals = true;
        element.FocusVisualMargin = new Thickness(-3);
        element.KeyDown += (_, e) =>
        {
            if (e.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Space) open();
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(element, name);
    }

    /* ------------------------------------------------------------- Motion */

    /// <summary>
    /// The "rise" entry: fade in from 14px below, staggered by <paramref name="delayMs"/>.
    /// Skipped when the system asks for reduced motion.
    /// </summary>
    public static void Rise(UIElement element, int delayMs = 0)
    {
        if (!OnyxMotion.Enabled) return;
        var transform = Transform(element);
        transform.Y = 14;
        element.Opacity = 0;
        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
        var story = new Storyboard();
        var begin = TimeSpan.FromMilliseconds(delayMs);
        var duration = new Duration(TimeSpan.FromMilliseconds(450));

        var fade = new DoubleAnimation { From = 0, To = 1, Duration = duration, BeginTime = begin, EasingFunction = ease };
        Storyboard.SetTarget(fade, element);
        Storyboard.SetTargetProperty(fade, "Opacity");
        story.Children.Add(fade);

        var slide = new DoubleAnimation { From = 14, To = 0, Duration = duration, BeginTime = begin, EasingFunction = ease };
        Storyboard.SetTarget(slide, transform);
        Storyboard.SetTargetProperty(slide, "Y");
        story.Children.Add(slide);
        story.Begin();
    }

    /// <summary>
    /// The entry of something a click opened in place: a short fade, down from
    /// under the button. Unlike <see cref="Rise"/> it ends at the element's own
    /// opacity and lets go, so a dimmed card stays dimmed.
    /// </summary>
    public static void Reveal(UIElement element)
    {
        if (!OnyxMotion.Enabled) return;
        var duration = new Duration(TimeSpan.FromMilliseconds(200));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var story = new Storyboard();
        var fade = new DoubleAnimation { From = 0, To = element.Opacity, Duration = duration, EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        Storyboard.SetTarget(fade, element);
        Storyboard.SetTargetProperty(fade, "Opacity");
        story.Children.Add(fade);
        var slide = new DoubleAnimation { From = -8, To = 0, Duration = duration, EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        Storyboard.SetTarget(slide, Transform(element));
        Storyboard.SetTargetProperty(slide, "Y");
        story.Children.Add(slide);
        story.Begin();
    }
}
