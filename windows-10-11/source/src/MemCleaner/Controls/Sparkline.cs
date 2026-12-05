using System.Windows;
using System.Windows.Media;

namespace MemCleaner.Controls;

public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples), typeof(IEnumerable<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSamplesChanged));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(DefaultAccent(), FrameworkPropertyMetadataOptions.AffectsRender, OnAccentChanged));

    private double[] _display = Array.Empty<double>();
    private StreamGeometry? _fillGeometry;
    private StreamGeometry? _lineGeometry;
    private bool _geometryDirty = true;
    private Point _lastPoint;
    private Pen? _linePen;
    private Brush? _fillBrush;
    private Brush? _haloBrush;
    private Brush? _dotBrush;
    private SolidColorBrush? _cachedAccent;

    public IEnumerable<double>? Samples
    {
        get => (IEnumerable<double>?)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    protected override void OnRender(DrawingContext context)
    {
        if (_display.Length < 2 || ActualWidth < 20 || ActualHeight < 10)
        {
            return;
        }

        if (_geometryDirty)
        {
            RebuildGeometry();
        }

        if (_fillGeometry is null || _lineGeometry is null)
        {
            return;
        }

        var accent = AccentBrush as SolidColorBrush ?? DefaultAccent();
        EnsureBrushes(accent);
        context.DrawGeometry(_fillBrush, null, _fillGeometry);
        context.DrawGeometry(null, _linePen, _lineGeometry);

        context.DrawEllipse(_haloBrush, null, _lastPoint, 6, 6);
        context.DrawEllipse(_dotBrush, null, _lastPoint, 2.6, 2.6);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        _geometryDirty = true;
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    private static void OnSamplesChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        var control = (Sparkline)dependencyObject;
        control._display = (args.NewValue as IEnumerable<double>)?.ToArray() ?? Array.Empty<double>();
        control._geometryDirty = true;
        control.InvalidateVisual();
    }

    private static void OnAccentChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        var control = (Sparkline)dependencyObject;
        control._cachedAccent = null;
        control.InvalidateVisual();
    }

    private void RebuildGeometry()
    {
        _geometryDirty = false;
        if (_display.Length < 2 || ActualWidth < 20 || ActualHeight < 10)
        {
            _fillGeometry = null;
            _lineGeometry = null;
            return;
        }

        var minimum = _display.Min();
        var maximum = _display.Max();
        if (maximum - minimum < 6)
        {
            var middle = (maximum + minimum) / 2;
            minimum = middle - 3;
            maximum = middle + 3;
        }

        var padding = (maximum - minimum) * 0.18;
        minimum -= padding;
        maximum += padding;
        var top = 4d;
        var bottom = ActualHeight - 2;
        var step = ActualWidth / (_display.Length - 1);
        var first = GetPoint(0, step, bottom, top, minimum, maximum);
        _lastPoint = GetPoint(_display.Length - 1, step, bottom, top, minimum, maximum);

        var fill = new StreamGeometry();
        using (var geometry = fill.Open())
        {
            geometry.BeginFigure(new Point(0, bottom), true, true);
            geometry.LineTo(first, true, false);
            for (var index = 1; index < _display.Length; index++)
            {
                geometry.LineTo(GetPoint(index, step, bottom, top, minimum, maximum), true, false);
            }
            geometry.LineTo(new Point(ActualWidth, bottom), true, false);
        }
        fill.Freeze();

        var line = new StreamGeometry();
        using (var geometry = line.Open())
        {
            geometry.BeginFigure(first, false, false);
            for (var index = 1; index < _display.Length; index++)
            {
                geometry.LineTo(GetPoint(index, step, bottom, top, minimum, maximum), true, false);
            }
        }
        line.Freeze();
        _fillGeometry = fill;
        _lineGeometry = line;
    }

    private Point GetPoint(int index, double step, double bottom, double top, double minimum, double maximum)
    {
        var ratio = (_display[index] - minimum) / (maximum - minimum);
        return new Point(index * step, bottom - ratio * (bottom - top));
    }

    private void EnsureBrushes(SolidColorBrush accent)
    {
        if (ReferenceEquals(_cachedAccent, accent) && _linePen is not null)
        {
            return;
        }

        _cachedAccent = accent;
        var color = accent.Color;
        var fill = new LinearGradientBrush(
            Color.FromArgb(52, color.R, color.G, color.B),
            Color.FromArgb(0, color.R, color.G, color.B),
            new Point(0, 0),
            new Point(0, 1));
        fill.Freeze();
        _fillBrush = fill;

        var line = new Pen(new SolidColorBrush(color), 1.8)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        line.Freeze();
        _linePen = line;

        var halo = new SolidColorBrush(Color.FromArgb(60, color.R, color.G, color.B));
        halo.Freeze();
        _haloBrush = halo;
        var dot = new SolidColorBrush(color);
        dot.Freeze();
        _dotBrush = dot;
    }

    private static SolidColorBrush DefaultAccent()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x84));
        brush.Freeze();
        return brush;
    }
}
