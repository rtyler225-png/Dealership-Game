using DealershipTycoon.Sim.Economy;
using Godot;

namespace DealershipTycoon.Game.UI;

public static class ChartPalette
{
    public static readonly Color FieldBg = Color.FromHtml("#12161C");
    public static readonly Color GridLine = new(0.24f, 0.29f, 0.36f, 0.55f);
    public static readonly Color ZeroLine = new(0.55f, 0.61f, 0.70f, 0.70f);
    public static readonly Color SkyBlue = Color.FromHtml("#5AA8E6");
    public static readonly Color Violet = Color.FromHtml("#A684E8");
    public static readonly Color Teal = Color.FromHtml("#4EC9B0");
    public static readonly Color Peach = Color.FromHtml("#F0A878");

    public static Color ForSliceKey(string key) => key switch
    {
        "wages" => SkyBlue,
        "recon" => UiTheme.Accent,
        "upkeep" => UiTheme.Mixed,
        "advertising" => Violet,
        "interest" => UiTheme.Negative,
        "bank" => Violet,
        "comebacks" => Peach,
        "factory_delivery" => Teal,
        "retail_cash" => UiTheme.Positive,
        "retail_loan" => SkyBlue,
        "loan_in" => Teal,
        "wholesale" => UiTheme.Mixed,
        _ => UiTheme.Muted,
    };
}

public sealed record ChartSeries(string Name, Color Color, double[] Values, bool AreaFill = false, bool Visible = true);

public sealed record HorizontalBarEntry(string Label, double Value, string DisplayValue, Color Color, string Detail = "");

public sealed record GroupedBarSeries(string Name, Color Color, double[] Values);

public sealed record DonutSliceEntry(string Label, double Value, string DisplayValue, double SharePct, Color Color);

/// <summary>Compact KPI trend sparkline rendered directly in KPI cards.</summary>
public sealed partial class SparklineControl : Control
{
    private double[] _values = [];
    private Color _color = UiTheme.Positive;

    public SparklineControl()
    {
        CustomMinimumSize = new Vector2(88, 22);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetValues(double[] values, bool positiveIsGood = true)
    {
        _values = values;
        if (values.Length >= 2)
        {
            double delta = values[^1] - values[0];
            _color = Math.Abs(delta) < 0.001
                ? UiTheme.Muted
                : (delta >= 0) == positiveIsGood ? UiTheme.Positive : UiTheme.Negative;
        }
        else
        {
            _color = UiTheme.Muted;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        if (w < 8 || h < 6) return;

        if (_values.Length < 2)
        {
            DrawLine(new Vector2(2, h * 0.5f), new Vector2(w - 2, h * 0.5f), UiTheme.Muted with { A = 0.45f }, 1.5f);
            return;
        }

        double min = _values.Min();
        double max = _values.Max();
        double span = max - min;
        if (span < 1e-6)
        {
            DrawLine(new Vector2(2, h * 0.5f), new Vector2(w - 2, h * 0.5f), _color, 1.8f);
            return;
        }

        const float padX = 2f, padY = 2f;
        float plotW = w - padX * 2f;
        float plotH = h - padY * 2f;
        var pts = new Vector2[_values.Length];
        for (int i = 0; i < _values.Length; i++)
        {
            float x = padX + plotW * (i / (float)(_values.Length - 1));
            float t = (float)((_values[i] - min) / span);
            float y = padY + plotH * (1f - t);
            pts[i] = new Vector2(x, y);
        }

        var fill = new Vector2[_values.Length + 2];
        Array.Copy(pts, fill, _values.Length);
        fill[_values.Length] = new Vector2(pts[^1].X, h - padY);
        fill[_values.Length + 1] = new Vector2(pts[0].X, h - padY);
        DrawColoredPolygon(fill, _color with { A = 0.16f });
        DrawPolyline(pts, _color, 1.8f, true);
        DrawCircle(pts[^1], 2.4f, _color);
    }
}

/// <summary>
/// Software Inc-style multi-series line &amp; area chart with rounded axis ticks, zero baseline,
/// translucent fill, and a live hover crosshair + readout tooltip.
/// </summary>
public sealed partial class LineChartControl : Control
{
    private string[] _xLabels = [];
    private IReadOnlyList<ChartSeries> _series = [];
    private Func<double, string> _formatY = v => $"{v:N0}";
    private double? _fixedMinY;
    private double? _fixedMaxY;
    private string _emptyMessage = "Advance a day to begin building daily trends.";
    private int _hoverIndex = -1;

    public LineChartControl(float minHeight = 220)
    {
        CustomMinimumSize = new Vector2(460, minHeight);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Stop;
    }

    public IReadOnlyList<ChartSeries> CurrentSeries => _series;
    public int XCount => _xLabels.Length;

    public void SetData(
        string[] xLabels,
        IReadOnlyList<ChartSeries> series,
        Func<double, string> formatY,
        double? fixedMinY = null,
        double? fixedMaxY = null,
        string? emptyMessage = null)
    {
        _xLabels = xLabels;
        _series = series;
        _formatY = formatY;
        _fixedMinY = fixedMinY;
        _fixedMaxY = fixedMaxY;
        if (!string.IsNullOrEmpty(emptyMessage)) _emptyMessage = emptyMessage;
        if (_hoverIndex >= _xLabels.Length) _hoverIndex = -1;
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit && _hoverIndex != -1)
        {
            _hoverIndex = -1;
            QueueRedraw();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseMotion motion) return;
        int n = _xLabels.Length;
        if (n < 1) return;

        float left = 72f;
        float right = Math.Max(left + 20f, Size.X - 18f);
        float mx = motion.Position.X;
        if (mx < left - 12f || mx > right + 12f)
        {
            if (_hoverIndex != -1) { _hoverIndex = -1; QueueRedraw(); }
            return;
        }

        int idx = n == 1
            ? 0
            : Math.Clamp((int)Math.Round((mx - left) / (right - left) * (n - 1)), 0, n - 1);
        if (idx != _hoverIndex)
        {
            _hoverIndex = idx;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        if (w < 40 || h < 40) return;

        var font = ThemeDB.FallbackFont;
        var bg = new StyleBoxFlat
        {
            BgColor = ChartPalette.FieldBg,
            BorderColor = UiTheme.PanelBorder,
        };
        bg.SetBorderWidthAll(1);
        bg.SetCornerRadiusAll(3);
        DrawStyleBox(bg, new Rect2(0, 0, w, h));

        var active = _series.Where(s => s.Visible && s.Values.Length > 0).ToList();
        int n = _xLabels.Length;
        if (n < 2 || active.Count == 0)
        {
            DrawString(font, new Vector2(18, h * 0.5f), _emptyMessage, HorizontalAlignment.Center, w - 36, 13, UiTheme.Muted);
            return;
        }

        float padLeft = 72f, padRight = 18f, padTop = 18f, padBottom = 28f;
        float plotW = Math.Max(40f, w - padLeft - padRight);
        float plotH = Math.Max(40f, h - padTop - padBottom);

        double rawMin = double.MaxValue, rawMax = double.MinValue;
        foreach (var s in active)
        {
            int count = Math.Min(n, s.Values.Length);
            for (int i = 0; i < count; i++)
            {
                if (s.Values[i] < rawMin) rawMin = s.Values[i];
                if (s.Values[i] > rawMax) rawMax = s.Values[i];
            }
        }

        double minY = _fixedMinY ?? rawMin;
        double maxY = _fixedMaxY ?? rawMax;
        if (Math.Abs(maxY - minY) < 1e-6)
        {
            double pad = Math.Max(1.0, Math.Abs(maxY) * 0.12);
            minY -= pad;
            maxY += pad;
        }
        else if (_fixedMinY is null || _fixedMaxY is null)
        {
            double margin = (maxY - minY) * 0.08;
            if (_fixedMinY is null) minY -= margin;
            if (_fixedMaxY is null) maxY += margin;
        }

        double spanY = Math.Max(1e-6, maxY - minY);
        float XAt(int i) => padLeft + plotW * (i / (float)(n - 1));
        float YAt(double val) => padTop + plotH * (float)(1.0 - (val - minY) / spanY);

        // Horizontal Y gridlines (5 ticks)
        const int gridSteps = 4;
        for (int g = 0; g <= gridSteps; g++)
        {
            double val = minY + spanY * (g / (double)gridSteps);
            float y = YAt(val);
            DrawLine(new Vector2(padLeft, y), new Vector2(padLeft + plotW, y), ChartPalette.GridLine, 1f);
            DrawString(font, new Vector2(4, y + 4), _formatY(val), HorizontalAlignment.Right, padLeft - 10, 11, UiTheme.Muted);
        }

        // Zero baseline when range crosses 0
        if (minY < 0 && maxY > 0)
        {
            float zy = YAt(0);
            DrawLine(new Vector2(padLeft, zy), new Vector2(padLeft + plotW, zy), ChartPalette.ZeroLine, 1.2f);
        }

        // X axis labels (up to 6 evenly spaced)
        int labelSteps = Math.Min(n - 1, Math.Max(2, (int)(plotW / 105f)));
        int lastLabelIdx = -1;
        for (int sIdx = 0; sIdx <= labelSteps; sIdx++)
        {
            int idx = (int)Math.Round(sIdx * (n - 1) / (double)labelSteps);
            if (idx == lastLabelIdx) continue;
            lastLabelIdx = idx;
            float x = XAt(idx);
            DrawLine(new Vector2(x, padTop), new Vector2(x, padTop + plotH), ChartPalette.GridLine with { A = 0.25f }, 1f);
            var align = idx == 0 ? HorizontalAlignment.Left : idx == n - 1 ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            float lx = idx == 0 ? x : idx == n - 1 ? x - 72f : x - 36f;
            DrawString(font, new Vector2(lx, padTop + plotH + 16), _xLabels[idx], align, 72f, 11, UiTheme.Muted);
        }

        // Series fills + lines
        float baselineY = minY < 0 && maxY > 0 ? YAt(0) : padTop + plotH;
        foreach (var s in active)
        {
            int count = Math.Min(n, s.Values.Length);
            if (count < 2) continue;
            var pts = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                pts[i] = new Vector2(XAt(i), YAt(s.Values[i]));
            }

            if (s.AreaFill)
            {
                var poly = new Vector2[count + 2];
                Array.Copy(pts, poly, count);
                poly[count] = new Vector2(pts[^1].X, baselineY);
                poly[count + 1] = new Vector2(pts[0].X, baselineY);
                DrawColoredPolygon(poly, s.Color with { A = 0.13f });
            }

            DrawPolyline(pts, s.Color, 2.2f, true);
            if (count <= 22)
            {
                foreach (var p in pts) DrawCircle(p, 2.8f, s.Color);
            }
        }

        // Hover crosshair + tooltip box
        if (_hoverIndex >= 0 && _hoverIndex < n)
        {
            float hx = XAt(_hoverIndex);
            DrawLine(new Vector2(hx, padTop), new Vector2(hx, padTop + plotH), UiTheme.TextPrimary with { A = 0.55f }, 1.2f);
            foreach (var s in active)
            {
                if (_hoverIndex >= s.Values.Length) continue;
                var pt = new Vector2(hx, YAt(s.Values[_hoverIndex]));
                DrawCircle(pt, 5.2f, ChartPalette.FieldBg);
                DrawCircle(pt, 3.8f, s.Color);
            }

            float lineH = 16f;
            float boxW = 192f;
            float boxH = 24f + active.Count * lineH;
            float bx = hx + 12f + boxW <= w - 8f ? hx + 12f : Math.Max(8f, hx - boxW - 12f);
            float by = Math.Clamp(padTop + 6f, 6f, h - boxH - 6f);
            var tipStyle = UiTheme.Box(UiTheme.PanelColor with { A = 0.96f }, 8, 6);
            tipStyle.BorderColor = UiTheme.PanelBorder;
            tipStyle.SetBorderWidthAll(1);
            DrawStyleBox(tipStyle, new Rect2(bx, by, boxW, boxH));

            DrawString(font, new Vector2(bx + 8, by + 16), _xLabels[_hoverIndex], HorizontalAlignment.Left, boxW - 16, 12, UiTheme.Accent);
            float ty = by + 33f;
            foreach (var s in active)
            {
                if (_hoverIndex >= s.Values.Length) continue;
                DrawCircle(new Vector2(bx + 12, ty - 4f), 3.5f, s.Color);
                DrawString(font, new Vector2(bx + 20, ty), s.Name, HorizontalAlignment.Left, 84, 11, UiTheme.Muted);
                DrawString(font, new Vector2(bx + 98, ty), _formatY(s.Values[_hoverIndex]), HorizontalAlignment.Right, boxW - 106, 11, UiTheme.TextPrimary);
                ty += lineH;
            }
        }
    }
}

/// <summary>
/// Dual-mode bar infographic control: supports horizontal breakdown bars (walkout reasons, segments)
/// and grouped vertical comparison bars (monthly profit/revenue/costs).
/// </summary>
public sealed partial class BarChartControl : Control
{
    private bool _horizontalMode = true;
    private IReadOnlyList<HorizontalBarEntry> _hBars = [];
    private string[] _groupLabels = [];
    private IReadOnlyList<GroupedBarSeries> _gSeries = [];
    private Func<double, string> _formatValue = v => $"{v:N0}";
    private string _emptyMessage = "No data recorded yet.";
    private int _hoverIndex = -1;

    public BarChartControl(float minHeight = 185)
    {
        CustomMinimumSize = new Vector2(360, minHeight);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Stop;
    }

    public int ItemCount => _horizontalMode ? _hBars.Count : _groupLabels.Length;

    public void SetHorizontalBars(IReadOnlyList<HorizontalBarEntry> bars, string? emptyMessage = null)
    {
        _horizontalMode = true;
        _hBars = bars;
        if (!string.IsNullOrEmpty(emptyMessage)) _emptyMessage = emptyMessage;
        _hoverIndex = -1;
        QueueRedraw();
    }

    public void SetGroupedBars(string[] groupLabels, IReadOnlyList<GroupedBarSeries> series, Func<double, string> formatValue,
        string? emptyMessage = null)
    {
        _horizontalMode = false;
        _groupLabels = groupLabels;
        _gSeries = series;
        _formatValue = formatValue;
        if (!string.IsNullOrEmpty(emptyMessage)) _emptyMessage = emptyMessage;
        _hoverIndex = -1;
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit && _hoverIndex != -1)
        {
            _hoverIndex = -1;
            QueueRedraw();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseMotion motion) return;
        int next = -1;
        if (_horizontalMode && _hBars.Count > 0)
        {
            float padTop = 10f, padBottom = 10f;
            float rowH = (Size.Y - padTop - padBottom) / _hBars.Count;
            if (rowH > 4f)
            {
                int idx = (int)((motion.Position.Y - padTop) / rowH);
                if (idx >= 0 && idx < _hBars.Count) next = idx;
            }
        }
        else if (!_horizontalMode && _groupLabels.Length > 0)
        {
            float padLeft = 66f, padRight = 14f;
            float plotW = Math.Max(20f, Size.X - padLeft - padRight);
            if (motion.Position.X >= padLeft && motion.Position.X <= padLeft + plotW)
            {
                next = Math.Clamp((int)((motion.Position.X - padLeft) / plotW * _groupLabels.Length), 0, _groupLabels.Length - 1);
            }
        }

        if (next != _hoverIndex)
        {
            _hoverIndex = next;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        if (w < 40 || h < 40) return;

        var font = ThemeDB.FallbackFont;
        var bg = new StyleBoxFlat
        {
            BgColor = ChartPalette.FieldBg,
            BorderColor = UiTheme.PanelBorder,
        };
        bg.SetBorderWidthAll(1);
        bg.SetCornerRadiusAll(3);
        DrawStyleBox(bg, new Rect2(0, 0, w, h));

        if (_horizontalMode) DrawHorizontal(font, w, h);
        else DrawGrouped(font, w, h);
    }

    private static string ClipLabel(string text, float maxWidthPx, int fontSize)
    {
        int approxChars = Math.Max(6, (int)(maxWidthPx / (fontSize * 0.56f)));
        return text.Length <= approxChars ? text : text[..(approxChars - 1)] + "…";
    }

    private void DrawHorizontal(Font font, float w, float h)
    {
        if (_hBars.Count == 0)
        {
            DrawString(font, new Vector2(12, h * 0.5f), _emptyMessage, HorizontalAlignment.Center, w - 24, 13, UiTheme.Muted);
            return;
        }

        float labelW = Math.Clamp(w * 0.38f, 110f, 185f);
        float valueW = 92f;
        float barAreaX = labelW + 10f;
        float barAreaW = Math.Max(40f, w - barAreaX - valueW - 14f);
        float padTop = 10f, padBottom = 10f;
        float rowH = (h - padTop - padBottom) / _hBars.Count;

        bool hasNeg = _hBars.Any(b => b.Value < 0);
        bool hasPos = _hBars.Any(b => b.Value > 0);
        double minVal = hasNeg ? _hBars.Min(b => b.Value) : 0;
        double maxVal = hasPos ? _hBars.Max(b => b.Value) : 0;
        double span = Math.Max(1.0, maxVal - minVal);
        float zeroX = barAreaX + (float)((0 - minVal) / span) * barAreaW;

        if (hasNeg && hasPos)
        {
            DrawLine(new Vector2(zeroX, padTop), new Vector2(zeroX, h - padBottom), ChartPalette.ZeroLine, 1f);
        }

        for (int i = 0; i < _hBars.Count; i++)
        {
            var bar = _hBars[i];
            float y = padTop + i * rowH;
            if (i == _hoverIndex)
            {
                DrawRect(new Rect2(4, y + 1, w - 8, rowH - 2), UiTheme.Hover with { A = 0.45f });
            }

            float textY = y + rowH * 0.5f + 4f;
            DrawString(font, new Vector2(10, textY), ClipLabel(bar.Label, labelW - 8, 12), HorizontalAlignment.Left, labelW - 8, 12,
                i == _hoverIndex ? Colors.White : UiTheme.TextPrimary);

            float barH = Math.Clamp(rowH * 0.58f, 8f, 20f);
            float barY = y + (rowH - barH) * 0.5f;
            float endX = barAreaX + (float)((bar.Value - minVal) / span) * barAreaW;
            float bx = Math.Min(zeroX, endX);
            float bw = Math.Max(Math.Abs(bar.Value) > 0.001 ? 3f : 0f, Math.Abs(endX - zeroX));
            if (bw > 0) DrawRect(new Rect2(bx, barY, bw, barH), bar.Color);

            DrawString(font, new Vector2(w - valueW - 8, textY), bar.DisplayValue, HorizontalAlignment.Right, valueW, 12,
                bar.Value < 0 ? UiTheme.Negative : UiTheme.TextPrimary);
        }
    }

    private void DrawGrouped(Font font, float w, float h)
    {
        if (_groupLabels.Length == 0 || _gSeries.Count == 0)
        {
            DrawString(font, new Vector2(12, h * 0.5f), _emptyMessage, HorizontalAlignment.Center, w - 24, 13, UiTheme.Muted);
            return;
        }

        // Top legend strip
        float lx = 12f;
        foreach (var s in _gSeries)
        {
            DrawRect(new Rect2(lx, 9, 10, 10), s.Color);
            DrawString(font, new Vector2(lx + 14, 18), s.Name, HorizontalAlignment.Left, 110, 11, UiTheme.Muted);
            lx += 14f + Math.Max(46f, s.Name.Length * 6.5f) + 14f;
        }

        float padLeft = 66f, padRight = 14f, padTop = 30f, padBottom = 26f;
        float plotW = Math.Max(40f, w - padLeft - padRight);
        float plotH = Math.Max(40f, h - padTop - padBottom);

        double minVal = 0, maxVal = 0;
        foreach (var s in _gSeries)
        {
            foreach (double v in s.Values)
            {
                if (v < minVal) minVal = v;
                if (v > maxVal) maxVal = v;
            }
        }
        if (Math.Abs(maxVal - minVal) < 1e-6) maxVal = 1000;
        double pad = (maxVal - minVal) * 0.1;
        if (minVal < 0) minVal -= pad;
        maxVal += pad;
        double span = Math.Max(1.0, maxVal - minVal);
        float YAt(double v) => padTop + plotH * (float)(1.0 - (v - minVal) / span);

        for (int g = 0; g <= 3; g++)
        {
            double val = minVal + span * (g / 3.0);
            float gy = YAt(val);
            DrawLine(new Vector2(padLeft, gy), new Vector2(padLeft + plotW, gy), ChartPalette.GridLine, 1f);
            DrawString(font, new Vector2(4, gy + 4), _formatValue(val), HorizontalAlignment.Right, padLeft - 8, 11, UiTheme.Muted);
        }

        float zeroY = YAt(0);
        DrawLine(new Vector2(padLeft, zeroY), new Vector2(padLeft + plotW, zeroY), ChartPalette.ZeroLine, 1.2f);

        int groups = _groupLabels.Length;
        float groupW = plotW / groups;
        int seriesCount = _gSeries.Count;
        float innerPad = Math.Clamp(groupW * 0.18f, 6f, 18f);
        float barGap = 2f;
        float barW = Math.Max(4f, (groupW - innerPad * 2f - barGap * (seriesCount - 1)) / seriesCount);

        for (int gIdx = 0; gIdx < groups; gIdx++)
        {
            float gx = padLeft + gIdx * groupW;
            if (gIdx == _hoverIndex)
            {
                DrawRect(new Rect2(gx + 2, padTop, groupW - 4, plotH), UiTheme.Hover with { A = 0.25f });
            }

            float bx = gx + innerPad;
            for (int sIdx = 0; sIdx < seriesCount; sIdx++)
            {
                double val = gIdx < _gSeries[sIdx].Values.Length ? _gSeries[sIdx].Values[gIdx] : 0;
                float vy = YAt(val);
                float top = Math.Min(vy, zeroY);
                float bh = Math.Max(Math.Abs(val) > 0.01 ? 2f : 0f, Math.Abs(vy - zeroY));
                if (bh > 0) DrawRect(new Rect2(bx, top, barW, bh), _gSeries[sIdx].Color);
                bx += barW + barGap;
            }

            DrawString(font, new Vector2(gx, padTop + plotH + 16), _groupLabels[gIdx], HorizontalAlignment.Center, groupW, 11,
                gIdx == _hoverIndex ? Colors.White : UiTheme.Muted);
        }
    }
}

/// <summary>Segmented ring donut infographic with centered metric and aligned breakdown legend.</summary>
public sealed partial class DonutChartControl : Control
{
    private string _centerTitle = string.Empty;
    private string _centerValue = string.Empty;
    private IReadOnlyList<DonutSliceEntry> _slices = [];
    private string _emptyMessage = "No activity yet.";

    public DonutChartControl(float minHeight = 185)
    {
        CustomMinimumSize = new Vector2(360, minHeight);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Pass;
    }

    public int SliceCount => _slices.Count;

    public void SetSlices(string centerTitle, string centerValue, IReadOnlyList<DonutSliceEntry> slices, string? emptyMessage = null)
    {
        _centerTitle = centerTitle;
        _centerValue = centerValue;
        _slices = slices;
        if (!string.IsNullOrEmpty(emptyMessage)) _emptyMessage = emptyMessage;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        if (w < 40 || h < 40) return;

        var font = ThemeDB.FallbackFont;
        var bg = new StyleBoxFlat
        {
            BgColor = ChartPalette.FieldBg,
            BorderColor = UiTheme.PanelBorder,
        };
        bg.SetBorderWidthAll(1);
        bg.SetCornerRadiusAll(3);
        DrawStyleBox(bg, new Rect2(0, 0, w, h));

        if (_slices.Count == 0 || _slices.Sum(s => s.Value) <= 0)
        {
            DrawString(font, new Vector2(12, h * 0.5f), _emptyMessage, HorizontalAlignment.Center, w - 24, 13, UiTheme.Muted);
            return;
        }

        float radius = Math.Clamp(Math.Min(w * 0.24f, h * 0.39f), 36f, 68f);
        float thickness = Math.Clamp(radius * 0.34f, 12f, 22f);
        var center = new Vector2(radius + 24f, h * 0.5f);

        double total = _slices.Sum(s => s.Value);
        float angle = -Mathf.Pi / 2f;
        foreach (var slice in _slices)
        {
            float sweep = (float)(slice.Value / total) * Mathf.Tau;
            if (sweep <= 0.002f) continue;
            int steps = Math.Max(8, (int)Math.Ceiling(sweep / 0.12f));
            DrawArc(center, radius - thickness * 0.5f, angle, angle + sweep - 0.02f, steps, slice.Color, thickness, true);
            angle += sweep;
        }

        // Inner label
        DrawString(font, new Vector2(center.X - radius + thickness, center.Y - 4), _centerTitle,
            HorizontalAlignment.Center, (radius - thickness) * 2, 11, UiTheme.Muted);
        DrawString(font, new Vector2(center.X - radius + thickness, center.Y + 12), _centerValue,
            HorizontalAlignment.Center, (radius - thickness) * 2, 13, UiTheme.TextPrimary);

        // Right-hand legend
        float legX = center.X + radius + 20f;
        float legW = Math.Max(80f, w - legX - 12f);
        int shown = Math.Min(_slices.Count, 7);
        float stepY = Math.Min(23f, (h - 20f) / Math.Max(1, shown));
        float ly = Math.Max(16f, (h - shown * stepY) * 0.5f + 12f);
        for (int i = 0; i < shown; i++)
        {
            var s = _slices[i];
            DrawCircle(new Vector2(legX + 4, ly - 4), 4.2f, s.Color);
            string clipped = s.Label.Length <= Math.Max(6, (int)((legW - 96) / 6.7f))
                ? s.Label
                : s.Label[..Math.Max(5, (int)((legW - 96) / 6.7f) - 1)] + "…";
            DrawString(font, new Vector2(legX + 14, ly), clipped, HorizontalAlignment.Left, legW - 96, 12, UiTheme.TextPrimary);
            DrawString(font, new Vector2(legX + legW - 88, ly), $"{s.DisplayValue} ({s.SharePct:0}%)",
                HorizontalAlignment.Right, 88, 11, UiTheme.Muted);
            ly += stepY;
        }
    }
}

/// <summary>Balance sheet stacked Assets vs Liabilities visual bar with net worth callout.</summary>
public sealed partial class StackedBalanceBarControl : Control
{
    private BalanceSheetSummary _sheet = new();

    public StackedBalanceBarControl()
    {
        CustomMinimumSize = new Vector2(560, 108);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Pass;
    }

    public void SetBalance(BalanceSheetSummary sheet)
    {
        _sheet = sheet;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        if (w < 60 || h < 50) return;

        var font = ThemeDB.FallbackFont;
        var bg = new StyleBoxFlat { BgColor = ChartPalette.FieldBg, BorderColor = UiTheme.PanelBorder };
        bg.SetBorderWidthAll(1);
        bg.SetCornerRadiusAll(3);
        DrawStyleBox(bg, new Rect2(0, 0, w, h));

        double posAssets = Math.Max(0, _sheet.Cash) + Math.Max(0, _sheet.InventoryCost) + Math.Max(0, _sheet.StoreLoansReceivable);
        double debt = Math.Max(0, _sheet.FloorplanDebt) + Math.Max(0, _sheet.BankLoanDebt);
        double scale = Math.Max(1000.0, Math.Max(posAssets, debt));

        float labelW = 92f;
        float rightTextW = 148f;
        float barX = labelW + 10f;
        float barMaxW = Math.Max(60f, w - barX - rightTextW - 14f);

        void DrawStackedRow(float y, string rowName, long totalVal, (string Name, long Val, Color Color)[] parts)
        {
            DrawString(font, new Vector2(12, y + 14), rowName, HorizontalAlignment.Left, labelW, 13, UiTheme.Muted);
            float cx = barX;
            foreach (var p in parts)
            {
                if (p.Val <= 0) continue;
                float pw = (float)(p.Val / scale) * barMaxW;
                DrawRect(new Rect2(cx, y + 2, Math.Max(2f, pw), 16f), p.Color);
                cx += pw;
            }
            DrawString(font, new Vector2(w - rightTextW - 12, y + 14), Ui.Money(totalVal), HorizontalAlignment.Right, rightTextW, 13,
                totalVal < 0 ? UiTheme.Negative : UiTheme.TextPrimary);
        }

        DrawStackedRow(12f, "Assets", _sheet.TotalAssets,
        [
            ("Cash", Math.Max(0, _sheet.Cash), UiTheme.Positive),
            ("Inventory", _sheet.InventoryCost, ChartPalette.SkyBlue),
            ("Loans out", _sheet.StoreLoansReceivable, ChartPalette.Teal),
        ]);

        DrawStackedRow(40f, "Debt", _sheet.TotalLiabilities,
        [
            ("Car loans", _sheet.FloorplanDebt, UiTheme.Accent),
            ("Bank loans", _sheet.BankLoanDebt, UiTheme.Negative),
        ]);

        // Legend & net worth summary bottom strip
        (string Name, Color Color)[] legend =
        [
            ($"Cash {Ui.Money(_sheet.Cash)}", UiTheme.Positive),
            ($"Stock {Ui.Money(_sheet.InventoryCost)}", ChartPalette.SkyBlue),
            ($"Receivables {Ui.Money(_sheet.StoreLoansReceivable)}", ChartPalette.Teal),
            ($"Car loans {Ui.Money(_sheet.FloorplanDebt)}", UiTheme.Accent),
            ($"Bank loans {Ui.Money(_sheet.BankLoanDebt)}", UiTheme.Negative),
        ];

        float lx = 12f;
        foreach (var (text, color) in legend)
        {
            DrawRect(new Rect2(lx, 76f, 8f, 8f), color);
            DrawString(font, new Vector2(lx + 12f, 84f), text, HorizontalAlignment.Left, 132f, 11, UiTheme.Muted);
            lx += Math.Min(142f, text.Length * 6.2f + 24f);
        }

        DrawString(font, new Vector2(w - 220f, 84f), $"Net worth {Ui.SignedMoney(_sheet.NetWorth)}",
            HorizontalAlignment.Right, 208f, 12, _sheet.NetWorth >= 0 ? UiTheme.Positive : UiTheme.Negative);
    }
}
