using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace ClientPlugin;

public enum GraphView
{
    FullScreen,
    CornerPanel,
}

public enum PanelCorner
{
    TopRight,
    TopLeft,
    BottomRight,
    BottomLeft,
}

// The graph, either full screen with all the detail or as a small panel in a corner. It
// never takes focus or input, so the game keeps running while it is open. A debug screen is
// used (like the FPS Counter plugin does) because the game restores those when it clears
// its screens, for example on loading a world.
internal class GraphOverlay : MyGuiScreenDebugBase
{
    public static bool Visible;

    private const string Font = "White";

    private static readonly Color PanelBackground = new(0, 0, 0, 170);
    private static readonly Color FullScreenBackground = new(0, 0, 0, 240);
    private static readonly Color ChartBackground = new(255, 255, 255, 18);
    private static readonly Color GridLineColor = new(255, 255, 255, 40);
    private static readonly Color FaintGridLine = new(255, 255, 255, 18);
    private static readonly Color TickColor = new(255, 255, 255, 70);
    private static readonly Color MarkedTickColor = new(255, 255, 255, 150);
    private static readonly Color EventLine = new(255, 230, 120, 120);
    private static readonly Color EventText = new(255, 230, 120, 255);
    private static readonly Color TextColor = new(230, 230, 230, 255);
    private static readonly Color DimText = new(160, 160, 160, 255);

    private static readonly Color FpsColor = new(90, 220, 90, 255);
    private static readonly Color ClientSimColor = new(80, 190, 255, 255);
    private static readonly Color ServerSimColor = new(255, 165, 60, 255);

    private static readonly ChartData FpsData = new(StatsHistory.Fps, "0", isFps: true);
    private static readonly ChartData ClientSimData = new(StatsHistory.ClientSim, "0.00", isFps: false);
    private static readonly ChartData ServerSimData = new(StatsHistory.ServerSim, "0.00", isFps: false);

    private static readonly int[] LabelIntervals = { 2, 4, 6, 10, 20, 30, 60 };

    public GraphOverlay() : base(new Vector2(0.5f, 0.5f), default(Vector2), null, isTopMostScreen: true)
    {
        m_isTopMostScreen = true;
        m_drawEvenWithoutFocus = true;
        CanHaveFocus = false;
        m_canShareInput = false;
        m_canCloseInCloseAllScreenCalls = false;
    }

    public override bool Draw()
    {
        if (!Visible)
            return true;

        var config = Config.Current;
        if (config.HideWithHud && MySession.Static != null && MyHud.HudState == 0)
            return true;

        try
        {
            DrawGraph(config);
        }
        catch (Exception e)
        {
            // Never let a drawing problem take the game down; turn the graph off instead.
            Visible = false;
            MyLog.Default.WriteLine($"{Plugin.Name}: drawing the graph failed, hiding it: {e}");
        }

        return true;
    }

    private struct Layout
    {
        public bool Detail;
        public int X, W, Header, H, Thickness, SmallHeight, PlotX, PlotW, MinorTick, MarkedTick, Step;
        public float TextScale, LabelScale;
        public bool HasWindow;
        public long WindowStart, WindowEnd;

        public int TimeX(long time) =>
            PlotX + (int)Math.Round((time - WindowStart) / (double)(WindowEnd - WindowStart) * PlotW);
    }

    private static void DrawGraph(Config config)
    {
        var screen = MyGuiManager.GetFullscreenRectangle();
        var size = Math.Max(0.5f, config.Scale);
        var detail = config.View == GraphView.FullScreen;

        // The corner panel scales with the size setting; full screen fills the screen and only
        // its text follows the setting.
        var unit = screen.Height / 1080f * (detail ? 1f : size);
        int Px(float v) => Math.Max(1, (int)Math.Round(v * unit));

        var showFps = config.ShowFps;
        var showClient = config.ShowClientSim;
        var showServer = config.ShowServerSim;
        var charts = (showFps ? 1 : 0) + (showClient ? 1 : 0) + (showServer ? 1 : 0);
        if (charts == 0)
            return;

        // DrawString already scales text with the screen, so only the user's size applies here.
        var textScale = (detail ? 0.8f : 0.62f) * size;
        var labelScale = textScale * 0.8f;
        var lineHeight = LineHeight(textScale);
        var smallHeight = LineHeight(labelScale);

        int x, y, width, height, pad, header, chartHeight, gap, titleRow;
        var timeRow = smallHeight + Px(detail ? 6 : 3);
        if (detail)
        {
            Rect(screen.X, screen.Y, screen.Width, screen.Height, FullScreenBackground);
            pad = 0;
            x = screen.X + Px(48);
            y = screen.Y + Px(32);
            width = screen.Width - 2 * Px(48);
            height = screen.Height - 2 * Px(32);
            header = lineHeight + Px(8);
            gap = Px(20);
            titleRow = lineHeight + Px(14);
            chartHeight = Math.Max(Px(60), (height - titleRow - timeRow - (charts - 1) * gap) / charts - header);
        }
        else
        {
            pad = Px(10);
            header = lineHeight + Px(4);
            chartHeight = Px(80);
            gap = Px(8);
            titleRow = header;
            width = Px(440);
            height = pad + titleRow + charts * (header + chartHeight + gap) - gap + timeRow + pad;
            var margin = Px(12);
            var right = config.Corner is PanelCorner.TopRight or PanelCorner.BottomRight;
            var bottom = config.Corner is PanelCorner.BottomRight or PanelCorner.BottomLeft;
            x = right ? screen.X + screen.Width - width - margin : screen.X + margin;
            y = bottom ? screen.Y + screen.Height - height - margin : screen.Y + margin;
            Rect(x, y, width, height, PanelBackground);
        }

        // One time window for every chart, so their minute ticks line up.
        var hasWindow = TimeWindow(out var windowStart, out var windowEnd);
        Text(Title(detail, hasWindow, windowStart, windowEnd), x + pad, y + pad, textScale, TextColor);
        if (detail)
            Text($"{StatsHistory.WorldText}   {DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}",
                x + width, y, textScale, DimText, MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);

        // One label margin for every chart too, wide enough for the widest value label.
        if (showFps) FpsData.Refresh();
        if (showClient) ClientSimData.Refresh();
        if (showServer) ServerSimData.Refresh();
        var gutter = 0;
        if (showFps) gutter = Math.Max(gutter, TextWidth(FpsData.Top.ToString(FpsData.Format), labelScale));
        if (showClient || showServer) gutter = Math.Max(gutter, TextWidth("0.00", labelScale));
        gutter += Px(8);

        var thickness = Px(2);
        var layout = new Layout
        {
            Detail = detail,
            X = x + pad,
            W = width - 2 * pad,
            Header = header,
            H = chartHeight,
            Thickness = thickness,
            TextScale = textScale,
            LabelScale = labelScale,
            SmallHeight = smallHeight,
            PlotX = x + pad + gutter,
            PlotW = width - 2 * pad - gutter - thickness,
            MinorTick = Px(detail ? 5 : 3),
            MarkedTick = Px(detail ? 10 : 7),
            Step = Math.Max(2, Px(detail ? 3 : 2)),
            HasWindow = hasWindow,
            WindowStart = windowStart,
            WindowEnd = windowEnd,
        };

        var cy = y + pad + titleRow;
        var first = true;

        if (showFps)
        {
            Chart("FPS", FpsData, FpsColor, null, cy, layout, first);
            cy += header + chartHeight + gap;
            first = false;
        }

        if (showClient)
        {
            var note = StatsHistory.InWorld ? null : "Not in a world";
            Chart("Client sim speed", ClientSimData, ClientSimColor, note, cy, layout, first);
            cy += header + chartHeight + gap;
            first = false;
        }

        if (showServer)
        {
            string note = null;
            if (!StatsHistory.InWorld)
                note = "Not in a world";
            else if (!StatsHistory.HasRemoteServer)
                note = "Single player or hosting: same as client";
            Chart("Server sim speed", ServerSimData, ServerSimColor, note, cy, layout, first);
            cy += header + chartHeight + gap;
        }

        TimeLabels(cy - gap + Px(detail ? 4 : 2), layout, Px(detail ? 16 : 8));
    }

    // The newest FPS sample (taken all the time, also on the menus) ends the window. It goes
    // back the history length, or to the oldest sample while the history fills up.
    private static bool TimeWindow(out long start, out long end)
    {
        var fps = StatsHistory.Fps;
        start = end = 0;
        if (fps.Count == 0)
            return false;

        end = fps.LatestTime;
        start = Math.Max(fps.Time(0), end - StatsHistory.HistoryMinutes * TimeSpan.TicksPerMinute);
        start = Math.Min(start, end - 10 * TimeSpan.TicksPerSecond);
        return true;
    }

    private static void Chart(string title, ChartData data, Color color, string note, int y, Layout l, bool first)
    {
        var top = data.Top;
        Text(title, l.X, y, l.TextScale, color);
        Text(l.Detail ? data.DetailText : data.PanelText, l.X + l.W, y, l.TextScale, TextColor,
            MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);

        var cy = y + l.Header;
        var h = l.H;
        var thickness = l.Thickness;
        Rect(l.X, cy, l.W, h, ChartBackground);

        // Value labels go in a margin on the left, so they never cover the line.
        var headroom = l.SmallHeight / 2 + 1;
        var plotTop = cy + headroom;
        var plotH = h - headroom - thickness;
        var plotBottom = plotTop + plotH + thickness;

        int Y(float v)
        {
            var clamped = Math.Max(0f, Math.Min(top, v));
            return plotTop + plotH - (int)Math.Round(clamped / top * plotH);
        }

        var grid = l.Detail ? data.DetailGrid : data.PanelGrid;
        foreach (var line in grid)
        {
            var lineY = Y(line.Value);
            Rect(l.PlotX, lineY, l.PlotW + thickness, 1, line.Label ? GridLineColor : FaintGridLine);
            if (line.Label)
                Text(line.Value.ToString(data.Format, CultureInfo.InvariantCulture), l.PlotX - 4, lineY - l.SmallHeight / 2,
                    l.LabelScale, DimText, MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);
        }

        if (l.HasWindow)
        {
            MinuteTicks(cy, plotBottom, l);
            if (l.Detail)
                EventMarkers(cy, plotBottom, l, first);
        }

        if (note != null && data.Series.Count == 0)
        {
            Text(note, l.PlotX + l.PlotW / 2, cy + h / 2, l.TextScale, DimText, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER);
            return;
        }

        if (!l.HasWindow || data.Series.Count == 0)
            return;

        // One point every few pixels. On a long history each point covers many samples: the
        // line is their average and a faint band shows their range, so short drops still show
        // without making the whole line look like the worst moment.
        var points = data.Points(Math.Max(1, l.PlotW / l.Step), l.WindowStart, l.WindowEnd);
        var band = new Color(color.R, color.G, color.B, 70);

        var prevY = -1;
        for (var p = 0; p < points; p++)
        {
            var mean = data.Mean[p];
            if (float.IsNaN(mean))
            {
                // No samples here: before this chart's history starts, or a loading screen.
                prevY = -1;
                continue;
            }

            var x0 = l.PlotX + (int)Math.Round(p * l.PlotW / (double)points);
            var x1 = l.PlotX + (int)Math.Round((p + 1) * l.PlotW / (double)points);
            var segment = Math.Max(1, x1 - x0);

            var yMin = Y(data.Min[p]);
            var yMax = Y(data.Max[p]);
            if (yMin - yMax > thickness)
                Rect(x0, yMax, segment, yMin - yMax + thickness, band);

            // The line: one rectangle per point, from the previous value to this one.
            var yAvg = Y(mean);
            var from = prevY < 0 ? yAvg : Math.Min(prevY, yAvg);
            var to = prevY < 0 ? yAvg : Math.Max(prevY, yAvg);
            Rect(x0, from, segment, to - from + thickness, color);
            prevY = yAvg;
        }
    }

    // A tick at the bottom of the chart for every whole minute of the log's clock. Every
    // other one (the even minutes) is taller; full screen also draws a faint line up the chart.
    private static void MinuteTicks(int top, int bottom, Layout l)
    {
        const long minute = TimeSpan.TicksPerMinute;
        for (var t = (l.WindowStart + minute - 1) / minute * minute; t <= l.WindowEnd; t += minute)
        {
            var marked = t / minute % 2 == 0;
            var tx = Math.Min(l.TimeX(t), l.PlotX + l.PlotW);
            if (marked && l.Detail)
                Rect(tx, top, 1, bottom - top, FaintGridLine);
            var height = marked ? l.MarkedTick : l.MinorTick;
            Rect(tx, bottom - height, 1, height, marked ? MarkedTickColor : TickColor);
        }
    }

    // World loaded / left: a line through every chart, named in the first one. Names that
    // would overlap go on a second row; a third one that close is left out.
    private static readonly int[] LabelRowEnds = new int[2];

    private static void EventMarkers(int top, int bottom, Layout l, bool label)
    {
        LabelRowEnds[0] = LabelRowEnds[1] = int.MinValue;
        foreach (var e in StatsHistory.Events)
        {
            if (e.Time < l.WindowStart || e.Time > l.WindowEnd)
                continue;

            var ex = l.TimeX(e.Time);
            Rect(ex, top, 1, bottom - top, EventLine);
            if (!label)
                continue;

            var textWidth = TextWidth(e.Text, l.LabelScale);
            var right = ex + 4 + textWidth > l.PlotX + l.PlotW;
            var start = right ? ex - 4 - textWidth : ex + 4;
            var row = start >= LabelRowEnds[0] ? 0 : start >= LabelRowEnds[1] ? 1 : -1;
            if (row < 0)
                continue;

            Text(e.Text, right ? ex - 4 : ex + 4, top + 2 + row * (l.SmallHeight + 2), l.LabelScale, EventText,
                right ? MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP : MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
            LabelRowEnds[row] = start + textWidth + 8;
        }
    }

    // Clock times under the last chart, on marked ticks. Every marked tick gets one when
    // there is room, otherwise every 4, 6, 10, 20, 30 or 60 minutes, on round times.
    private static void TimeLabels(int y, Layout l, int spacing)
    {
        if (!l.HasWindow)
            return;

        const long minute = TimeSpan.TicksPerMinute;
        var labelWidth = TextWidth("00:00", l.LabelScale);
        var pixelsPerMinute = l.PlotW * minute / (double)(l.WindowEnd - l.WindowStart);
        var every = 0;
        foreach (var candidate in LabelIntervals)
        {
            if (candidate * pixelsPerMinute >= labelWidth + spacing)
            {
                every = candidate;
                break;
            }
        }

        if (every == 0)
            return;

        for (var t = (l.WindowStart + minute - 1) / minute * minute; t <= l.WindowEnd; t += minute)
        {
            if (t / minute % every != 0)
                continue;

            var tx = l.TimeX(t);
            if (tx - labelWidth / 2 < l.X || tx + labelWidth / 2 > l.X + l.W)
                continue;

            Text(new DateTime(t).ToString("HH:mm", CultureInfo.InvariantCulture), tx, y, l.LabelScale, DimText,
                MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP);
        }
    }

    // "last 45 min", or while the history is still filling up, how much it holds so far.
    private static string Title(bool detail, bool hasWindow, long start, long end)
    {
        var name = detail ? "Sim Speed Graph" : "Performance";
        var limit = StatsHistory.HistoryMinutes;
        if (!hasWindow)
            return name;

        var held = (end - start) / (double)TimeSpan.TicksPerSecond;
        if (held >= limit * 60 - 1)
            return $"{name}, last {limit} min";
        var heldText = held < 120 ? $"{(int)held} s" : $"{(int)(held / 60)} min";
        return $"{name}, last {heldText} (fills up to {limit} min)";
    }

    private static int TextWidth(string text, float scale)
    {
        var size = MyGuiManager.GetScreenSizeFromNormalizedSize(MyGuiManager.MeasureString(Font, text, scale));
        return Math.Max(1, (int)Math.Ceiling(size.X));
    }

    private static int LineHeight(float scale)
    {
        var size = MyGuiManager.GetScreenSizeFromNormalizedSize(MyGuiManager.MeasureString(Font, "Ag", scale));
        return Math.Max(1, (int)Math.Ceiling(size.Y));
    }

    private static void Rect(int x, int y, int w, int h, Color color) =>
        MyGuiManager.DrawSpriteBatch(MyGuiConstants.BLANK_TEXTURE, x, y, w, h, color);

    private static void Text(string text, int x, int y, float scale, Color color,
        MyGuiDrawAlignEnum align = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP)
    {
        var position = MyGuiManager.GetNormalizedCoordinateFromScreenCoordinate(new Vector2(x, y));
        MyGuiManager.DrawString(Font, text, position, scale, color, align);
    }
}

internal readonly struct GridLine
{
    public readonly float Value;
    public readonly bool Label;

    public GridLine(float value, bool label)
    {
        Value = value;
        Label = label;
    }
}

// Everything a chart needs from its series, worked out again only when a new sample
// arrives (four times a second) or the graph's size changes, not on every frame.
internal sealed class ChartData
{
    // Sim speed: anything under this counts as slowed down in the full screen numbers.
    public const float SlowSim = 0.9f;

    public readonly Series Series;
    public readonly string Format;
    private readonly bool isFps;

    public float Top { get; private set; } = 1f;
    public string PanelText { get; private set; } = "-";
    public string DetailText { get; private set; } = "-";
    public List<GridLine> PanelGrid { get; } = new();
    public List<GridLine> DetailGrid { get; } = new();
    public float[] Min = new float[0];
    public float[] Mean = new float[0];
    public float[] Max = new float[0];

    private static readonly float[] FpsSteps = { 10f, 15f, 20f, 30f, 60f, 120f, 240f, 480f };

    private int summaryVersion = -1;
    private float[] sorted = new float[0];
    private float fpsStep = 10f;

    public ChartData(Series series, string format, bool isFps)
    {
        Series = series;
        Format = format;
        this.isFps = isFps;
    }

    // Called before Top, the grids and the texts are read.
    public void Refresh()
    {
        if (summaryVersion == Series.Version)
            return;
        summaryVersion = Series.Version;

        // The numbers leave out the first moments after a world load (see StatsHistory.SettleTicks).
        // The top of the FPS chart still fits every sample, as all of them are drawn.
        var count = Series.Count;
        var drawnHigh = float.MinValue;
        var highest = float.MinValue;
        var lowest = float.MaxValue;
        double sum = 0;
        var slow = 0;
        var kept = 0;
        var loadIndex = 0;
        if (sorted.Length < count)
            sorted = new float[count + 256];
        for (var i = 0; i < count; i++)
        {
            var v = Series[i];
            if (v > drawnHigh) drawnHigh = v;
            if (StatsHistory.Settling(Series.Time(i), ref loadIndex))
                continue;
            sorted[kept++] = v;
            sum += v;
            if (v > highest) highest = v;
            if (v < lowest) lowest = v;
            if (v < SlowSim) slow++;
        }

        // FPS: at least 60, rounded up to a grid step that gives at most seven lines. Sim speed:
        // always 1.00, full speed; the rare moment above it is drawn on the top line.
        if (isFps)
        {
            var fpsHigh = Math.Max(60f, count == 0 ? 0f : drawnHigh);
            foreach (var candidate in FpsSteps)
            {
                fpsStep = candidate;
                if (Math.Ceiling(fpsHigh / candidate) <= 7)
                    break;
            }

            Top = (float)Math.Ceiling(fpsHigh / fpsStep) * fpsStep;
        }
        else
        {
            Top = 1f;
        }

        BuildGrids();

        if (count == 0)
        {
            PanelText = DetailText = "-";
            return;
        }

        // Only just loaded in: nothing settled to sum up yet.
        if (kept == 0)
        {
            PanelText = $"now {F(Series.Latest)}   settling after load";
            DetailText = $"now {F(Series.Latest)}    settling after the world load, numbers start in a moment";
            return;
        }

        var avg = (float)(sum / kept);
        PanelText = $"now {F(Series.Latest)}   avg {F(avg)}   low {F(lowest)}";
        if (isFps)
        {
            DetailText = $"now {F(Series.Latest)}    avg {F(avg)}    1% low {F(Percentile(kept, 0.01))}    min {F(lowest)}    max {F(highest)}";
        }
        else
        {
            var share = slow * 100.0 / kept;
            DetailText = $"now {F(Series.Latest)}    avg {F(avg)}    min {F(lowest)}    max {F(highest)}    under {F(SlowSim)}: {share.ToString(share < 10 ? "0.0" : "0", CultureInfo.InvariantCulture)}% of the time";
        }
    }

    private string F(float value) => value.ToString(Format, CultureInfo.InvariantCulture);

    // The value the given share of the kept samples is at or below, e.g. 0.01 for the "1% low".
    private float Percentile(int kept, double share)
    {
        Array.Sort(sorted, 0, kept);
        return sorted[Math.Min(kept - 1, (int)(kept * share))];
    }

    private void BuildGrids()
    {
        PanelGrid.Clear();
        DetailGrid.Clear();
        if (isFps)
        {
            PanelGrid.Add(new GridLine(Top, true));
            PanelGrid.Add(new GridLine(Top / 2f, true));

            DetailGrid.Add(new GridLine(0f, true));
            for (var v = fpsStep; v <= Top + 0.01f; v += fpsStep)
                DetailGrid.Add(new GridLine(v, true));
        }
        else
        {
            PanelGrid.Add(new GridLine(1f, true));
            PanelGrid.Add(new GridLine(0.5f, true));

            // Every 0.10, labelled every 0.20.
            for (var i = 0; i <= 10; i++)
                DetailGrid.Add(new GridLine(i / 10f, i % 2 == 0));
        }
    }

    // Samples further apart than this are a gap (a loading screen), not a slow frame.
    private const long GapTicks = 5 * TimeSpan.TicksPerSecond;

    private int pointsVersion = -1;
    private int maxPoints = -1;
    private long pointsStart, pointsEnd;
    private int[] counts = new int[0];

    // Splits the time window into maxPoints equal slices; each gets the min, average and
    // max of the samples taken in it, or NaN when there is no data for it.
    public int Points(int maxPoints, long windowStart, long windowEnd)
    {
        if (pointsVersion == Series.Version && this.maxPoints == maxPoints && pointsStart == windowStart && pointsEnd == windowEnd)
            return maxPoints;
        pointsVersion = Series.Version;
        this.maxPoints = maxPoints;
        pointsStart = windowStart;
        pointsEnd = windowEnd;

        if (Min.Length < maxPoints)
        {
            Min = new float[maxPoints];
            Mean = new float[maxPoints];
            Max = new float[maxPoints];
            counts = new int[maxPoints];
        }

        for (var p = 0; p < maxPoints; p++)
        {
            Min[p] = float.MaxValue;
            Max[p] = float.MinValue;
            Mean[p] = 0f;
            counts[p] = 0;
        }

        var span = (double)(windowEnd - windowStart);
        var previousPoint = -1;
        var previousTime = 0L;
        var previousValue = 0f;
        for (var i = 0; i < Series.Count; i++)
        {
            var t = Series.Time(i);
            if (t < windowStart)
                continue;

            var v = Series[i];
            var p = Math.Min(maxPoints - 1, (int)((t - windowStart) / span * maxPoints));

            // Slices the samples skipped over (shorter history than pixels) keep the previous
            // value, unless the samples are far enough apart to be a gap.
            if (previousPoint >= 0 && p > previousPoint + 1 && t - previousTime <= GapTicks)
            {
                for (var q = previousPoint + 1; q < p; q++)
                    Put(q, previousValue);
            }

            Put(p, v);
            previousPoint = p;
            previousTime = t;
            previousValue = v;
        }

        for (var p = 0; p < maxPoints; p++)
            Mean[p] = counts[p] == 0 ? float.NaN : Mean[p] / counts[p];

        return maxPoints;
    }

    private void Put(int p, float v)
    {
        if (v < Min[p]) Min[p] = v;
        if (v > Max[p]) Max[p] = v;
        Mean[p] += v;
        counts[p]++;
    }
}
