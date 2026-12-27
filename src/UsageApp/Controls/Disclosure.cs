using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace UsageApp.Controls;

/// <summary>
/// A button that opens and closes what sits below it, marked by a chevron. The
/// same button stays through both states, so it keeps its place under the
/// pointer and the keyboard focus (rulebook: ui, "Hide, do not delete").
/// </summary>
public sealed class Disclosure
{
    private readonly TextBlock _label;
    private readonly FontIcon _chevron = new() { FontSize = 10 };

    public Button Button { get; }

    public Disclosure(Button button)
    {
        Button = button;
        _label = button.Content as TextBlock ?? new TextBlock();
        button.Content = null;
        if (_label.ReadLocalValue(TextBlock.ForegroundProperty) is Microsoft.UI.Xaml.Media.Brush ink) _chevron.Foreground = ink;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        row.Children.Add(_label);
        row.Children.Add(_chevron);
        button.Content = row;
    }

    public void Set(string label, bool open)
    {
        _label.Text = label;
        _chevron.Glyph = open ? "\uE70E" : "\uE70D";
        AutomationProperties.SetName(Button, label);
    }
}
