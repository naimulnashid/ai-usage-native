using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using UsageApp.Theme;
using UsageCore.Model;
using UsageCore.View;
using Windows.Foundation;

namespace UsageApp.Charting;

/// <summary>
/// Daily columns stacked by model - tokens or spend. The app's own chart on
/// Onyx's kit: Onyx has no stacked column chart, and here the order and the
/// shade carry the price.
/// </summary>
/// <remarks>
/// Bands are ordered most-expensive-first from the bottom, so the darkest
/// shades sit at the base of each column: the dearer share of a day is
/// readable at a glance. The shade is the price encoding (see ModelColors),
/// so colour alone is never how a band is read - the tooltip names each one.
/// </remarks>
public sealed class StackedBarChart : ChartSurface
{
    private const double Top = 8, Right = 28, Bottom = 4, Left = 4;

    private readonly List<DailyEntry> _days;
    private readonly List<string> _models;
    private readonly Func<UsageCell, double> _value;
    private readonly Func<double, string> _axisFormat;
    private readonly Func<double, string> _valueFormat;
    private readonly List<(double X, double Width)> _bands = [];
    private Rectangle? _wash;
    private double _plotTop, _plotBottom;

    public StackedBarChart(
        IReadOnlyList<DailyEntry> days,
        IReadOnlyList<string> modelsByPriceDesc,
        Func<UsageCell, double> value,
        Func<double, string> axisFormat,
        Func<double, string> valueFormat,
        double height = 300,
        bool animate = true)
        : base(height, animate)
    {
        _days = days.ToList();
        _models = modelsByPriceDesc.ToList();
        _value = value;
        _axisFormat = axisFormat;
        _valueFormat = valueFormat;
    }

    private double ValueOf(DailyEntry day, string model) =>
        day.PerModel.TryGetValue(model, out var cell) ? _value(cell) : 0;

    protected override void Draw(bool animate)
    {
        _bands.Clear();
        var plotLeft = Left + ChartKit.YAxisWidth;
        var plotRight = W - Right;
        _plotTop = Top;
        _plotBottom = H - Bottom - ChartKit.XAxisHeight;
        var plotW = Math.Max(1, plotRight - plotLeft);
        var plotH = Math.Max(1, _plotBottom - _plotTop);

        var maxTotal = _days.Count == 0 ? 0 : _days.Max(d => _models.Sum(m => ValueOf(d, m)));
        var top = ChartKit.YGrid(Plot, maxTotal, _axisFormat, plotLeft, plotRight, _plotTop, _plotBottom);
        double Y(double v) => _plotBottom - (top > 0 ? v / top : 0) * plotH;

        // The hover wash sits behind the bars.
        _wash = new Rectangle { Fill = OnyxTheme.ChartCursorBrush, Visibility = Visibility.Collapsed, Height = plotH };
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(_wash, _plotTop);
        Plot.Children.Add(_wash);

        var n = _days.Count;
        var band = plotW / Math.Max(1, n);
        var gap = band * 0.1; // Recharts' default 10% category gap each side
        var barW = Math.Max(1, band - 2 * gap);

        var bars = new Microsoft.UI.Xaml.Controls.Canvas();
        for (var i = 0; i < n; i++)
        {
            var x = plotLeft + i * band;
            _bands.Add((x, band));
            double stacked = 0;
            // The column's top is rounded as Onyx's column charts are (radius 5,
            // Charts.cs), so only the topmost band gets the corners.
            var topModel = _models.LastOrDefault(m => ValueOf(_days[i], m) > 0);
            foreach (var model in _models)
            {
                var v = ValueOf(_days[i], model);
                if (v <= 0) continue;
                var y0 = Y(stacked);
                var y1 = Y(stacked + v);
                stacked += v;
                bars.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
                {
                    Data = ChartKit.RoundedTop(new Rect(x + gap, y1, barW, Math.Max(0, y0 - y1)), model == topModel ? 5 : 0),
                    Fill = AgentTheme.ModelBrush(model),
                });
            }
        }
        Plot.Children.Add(bars);

        var centres = Enumerable.Range(0, n).Select(i => plotLeft + (i + 0.5) * band).ToList();
        ChartKit.CategoryLabels(Plot, [.. _days.Select(d => Format.DateShort(d.Date))], centres, _plotBottom + ChartKit.XAxisHeight / 2 + 2, 0, W);
        if (animate) ChartKit.GrowUp(bars, _plotBottom);
    }

    protected override void OnHover(Point at)
    {
        if (_bands.Count == 0 || _wash is null) return;
        var index = _bands.FindIndex(b => at.X >= b.X && at.X < b.X + b.Width);
        if (index < 0 || at.Y < _plotTop || at.Y > _plotBottom)
        {
            ClearHover();
            return;
        }
        _wash.Width = _bands[index].Width;
        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(_wash, _bands[index].X);
        _wash.Visibility = Visibility.Visible;

        var day = _days[index];
        var entries = _models
            .Select(m => (Model: m, Value: ValueOf(day, m)))
            .Where(e => e.Value > 0)
            .OrderByDescending(e => e.Value)
            .ToList();
        var total = entries.Sum(e => e.Value);
        // A window has a column for every day, idle ones included.
        if (entries.Count == 0)
        {
            Tooltip.Show(at, Format.DateLong(day.Date), note: "No activity");
            return;
        }
        Tooltip.Show(at, Format.DateLong(day.Date), _valueFormat(total), rows:
            [.. entries.Select(e => new TooltipRow(Format.Model(e.Model), _valueFormat(e.Value), Charts.FormatShare(Charts.ShareOf(e.Value, total)), AgentTheme.ModelColor(e.Model)))]);
    }

    protected override void ClearHover()
    {
        base.ClearHover();
        if (_wash is not null) _wash.Visibility = Visibility.Collapsed;
    }
}
