using System;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace ClientPlugin;

public enum PanelCorner
{
    TopRight,
    TopLeft,
    BottomRight,
    BottomLeft,
}

// The graph panel. It never takes focus or input, so the game keeps playing while it is
// open. A debug screen is used (like the FPS Counter plugin does) because the game
// restores those when it clears its screens, for example on loading a world.
internal class GraphOverlay : MyGuiScreenDebugBase
{
    public static bool Visible;

    private const string Font = "White";

    private static readonly Color Background = new(0, 0, 0, 170);
    private static readonly Color ChartBackground = new(255, 255, 255, 18);
    private static readonly Color GridLine = new(255, 255, 255, 40);
    private static readonly Color TextColor = new(230, 230, 230, 255);
    private static readonly Color DimText = new(160, 160, 160, 255);
    private static readonly Color TickColor = new(255, 255, 255, 70);
    private static readonly Color MarkedTickColor = new(255, 255, 255, 150);

    private static readonly Color FpsColor = new(90, 220, 90, 255);
    private static readonly Color ClientSimColor = new(80, 190, 255, 255);
    private static readonly Color ServerSimColor = new(255, 165, 60, 255);

    private static readonly ChartData FpsData = new(StatsHistory.Fps, "0", isFps: true);
    private static readonly ChartData ClientSimData = new(StatsHistory.ClientSim, "0.00", isFps: false);
    private static readonly ChartData ServerSimData = new(StatsHistory.ServerSim, "0.00", isFps: false);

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
            DrawPanel(config);
        }
        catch (Exception e)
        {
            // Never let a drawing problem take the game down; turn the panel off instead.
            Visible = false;
            MyLog.Default.WriteLine($"{Plugin.Name}: drawing the graph failed, hiding it: {e}");
        }

        return true;
    }

    private static void DrawPanel(Config config)
    {
        var screen = MyGuiManager.GetFullscreenRectangle();
        var unit = screen.Height / 1080f * Math.Max(0.5f, config.Scale);

        int Px(float v) => Math.Max(1, (int)Math.Round(v * unit));

        var showFps = config.ShowFps;
        var showClient = config.ShowClientSim;
        var showServer = config.ShowServerSim;
        var charts = (showFps ? 1 : 0) + (showClient ? 1 : 0) + (showServer ? 1 : 0);
        if (charts == 0)
            return;

        // DrawString already scales text with the screen, so only the user's size applies here.
        var textScale = 0.62f * Math.Max(0.5f, config.Scale);
        var labelScale = textScale * 0.8f;
        var lineHeight = LineHeight(textScale);
        var smallHeight = LineHeight(labelScale);

        var pad = Px(10);
        var header = lineHeight + Px(4);
        var chartHeight = Px(80);
        var gap = Px(8);
        var timeRow = smallHeight + Px(3);
        var width = Px(440);
        var height = pad + header + charts * (header + chartHeight + gap) - gap + timeRow + pad;
        var margin = Px(12);

        var right = config.Corner is PanelCorner.TopRight or PanelCorner.BottomRight;
        var bottom = config.Corner is PanelCorner.BottomRight or PanelCorner.BottomLeft;
        var x = right ? screen.X + screen.Width - width - margin : screen.X + margin;
        var y = bottom ? screen.Y + screen.Height - height - margin : screen.Y + margin;

        Rect(x, y, width, height, Background);

        // One time window for every chart, so their minute ticks line up.
        var hasWindow = TimeWindow(out var windowStart, out var windowEnd);
        Text(Title(hasWindow, windowStart, windowEnd), x + pad, y + pad, textScale, TextColor);

        // One label margin for every chart too, wide enough for the widest top value.
        if (showFps) FpsData.Refresh();
        if (showClient) ClientSimData.Refresh();
        if (showServer) ServerSimData.Refresh();
        var gutter = 0;
        if (showFps) gutter = Math.Max(gutter, TextWidth(FpsData.Top.ToString(FpsData.Format), labelScale));
        if (showClient) gutter = Math.Max(gutter, TextWidth(ClientSimData.Top.ToString(ClientSimData.Format), labelScale));
        if (showServer) gutter = Math.Max(gutter, TextWidth(ServerSimData.Top.ToString(ServerSimData.Format), labelScale));
        gutter += Px(8);

        var layout = new ChartLayout
        {
            X = x + pad,
            W = width - 2 * pad,
            Header = header,
            H = chartHeight,
            Thickness = Px(2),
            TextScale = textScale,
            LabelScale = labelScale,
            SmallHeight = smallHeight,
            PlotX = x + pad + gutter,
            PlotW = width - 2 * pad - gutter - Px(2),
            MinorTick = Px(3),
            MarkedTick = Px(7),
            HasWindow = hasWindow,
            WindowStart = windowStart,
            WindowEnd = windowEnd,
        };

        var cy = y + pad + header;

        if (showFps)
        {
            Chart("FPS", FpsData, FpsColor, null, cy, layout);
            cy += header + chartHeight + gap;
        }

        if (showClient)
        {
            var note = StatsHistory.InWorld ? null : "Not in a world";
            Chart("Client sim speed", ClientSimData, ClientSimColor, note, cy, layout);
            cy += header + chartHeight + gap;
        }

        if (showServer)
        {
            string note = null;
            if (!StatsHistory.InWorld)
                note = "Not in a world";
            else if (!StatsHistory.HasRemoteServer)
                note = "Single player or hosting: same as client";
            Chart("Server sim speed", ServerSimData, ServerSimColor, note, cy, layout);
            cy += header + chartHeight + gap;
        }

        TimeLabels(cy - gap + Px(2), layout, Px(8));
    }

    private struct ChartLayout
    {
        public int X, W, Header, H, Thickness, SmallHeight, PlotX, PlotW, MinorTick, MarkedTick;
        public float TextScale, LabelScale;
        public bool HasWindow;
        public long WindowStart, WindowEnd;

        public int TimeX(long time) =>
            PlotX + (int)Math.Round((time - WindowStart) / (double)(WindowEnd - WindowStart) * PlotW);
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

    private static void Chart(string title, ChartData data, Color color, string note, int y, ChartLayout l)
    {
        var format = data.Format;
        var top = data.Top;
        Text(title, l.X, y, l.TextScale, color);
        Text(data.ValuesText, l.X + l.W, y, l.TextScale, TextColor, MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);

        var cy = y + l.Header;
        var h = l.H;
        var thickness = l.Thickness;
        Rect(l.X, cy, l.W, h, ChartBackground);

        // Axis labels go in a margin on the left, so they never cover the line.
        var headroom = l.SmallHeight / 2 + 1;
        var plotTop = cy + headroom;
        var plotH = h - headroom - thickness;

        int Y(float v)
        {
            var clamped = Math.Max(0f, Math.Min(top, v));
            return plotTop + plotH - (int)Math.Round(clamped / top * plotH);
        }

        foreach (var value in new[] { top, data.GridValue })
        {
            var lineY = Y(value);
            Rect(l.PlotX, lineY, l.PlotW + thickness, 1, GridLine);
            Text(value.ToString(format), l.PlotX - 4, lineY - l.SmallHeight / 2, l.LabelScale, DimText,
                MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);
        }

        if (l.HasWindow)
            MinuteTicks(cy + h, l);

        if (note != null && data.Series.Count == 0)
        {
            Text(note, l.PlotX + l.PlotW / 2, cy + h / 2, l.TextScale, DimText, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER);
            return;
        }

        if (!l.HasWindow || data.Series.Count == 0)
            return;

        // At most one point per two pixels. On a long history each point covers many samples:
        // the line is their average and a faint band shows their range, so short drops
        // still show without making the whole line look like the worst moment.
        var points = data.Points(Math.Max(1, l.PlotW / 2), l.WindowStart, l.WindowEnd);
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
            if (yMin > yMax)
                Rect(x0, yMax, segment, yMin - yMax + thickness, band);

            // Step line: up or down to the new value, then across it.
            var yAvg = Y(mean);
            if (prevY >= 0 && prevY != yAvg)
                Rect(x0, Math.Min(prevY, yAvg), thickness, Math.Abs(yAvg - prevY) + thickness, color);
            Rect(x0, yAvg, segment, thickness, color);
            prevY = yAvg;
        }
    }

    // A tick at the bottom of the chart for every whole minute of the log's clock. Every
    // other one (the even minutes) is taller.
    private static void MinuteTicks(int bottom, ChartLayout l)
    {
        const long minute = TimeSpan.TicksPerMinute;
        for (var t = (l.WindowStart + minute - 1) / minute * minute; t <= l.WindowEnd; t += minute)
        {
            var marked = t / minute % 2 == 0;
            var height = marked ? l.MarkedTick : l.MinorTick;
            var tx = Math.Min(l.TimeX(t), l.PlotX + l.PlotW);
            Rect(tx, bottom - height, 1, height, marked ? MarkedTickColor : TickColor);
        }
    }

    // Clock times under the last chart, on marked ticks. Every marked tick gets one when
    // there is room, otherwise every 4, 6, 10, 20, 30 or 60 minutes, on round times.
    private static void TimeLabels(int y, ChartLayout l, int spacing)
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

            Text(new DateTime(t).ToString("HH:mm"), tx, y, l.LabelScale, DimText,
                MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP);
        }
    }

    private static readonly int[] LabelIntervals = { 2, 4, 6, 10, 20, 30, 60 };

    // "last 45 min", or while the history is still filling up, how much it holds so far.
    private static string Title(bool hasWindow, long start, long end)
    {
        var limit = StatsHistory.HistoryMinutes;
        if (!hasWindow)
            return "Performance";

        var held = (end - start) / (double)TimeSpan.TicksPerSecond;
        if (held >= limit * 60 - 1)
            return $"Performance, last {limit} min";
        var heldText = held < 120 ? $"{(int)held} s" : $"{(int)(held / 60)} min";
        return $"Performance, last {heldText} (fills up to {limit} min)";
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

// Everything a chart needs from its series, worked out again only when a new sample
// arrives (four times a second) or the graph's width changes, not on every frame.
internal sealed class ChartData
{
    public readonly Series Series;
    public readonly string Format;
    private readonly bool isFps;

    public float Top { get; private set; } = 1f;
    public float GridValue { get; private set; } = 0.5f;
    public string ValuesText { get; private set; } = "-";
    public float[] Min = new float[0];
    public float[] Mean = new float[0];
    public float[] Max = new float[0];

    private int summaryVersion = -1;

    public ChartData(Series series, string format, bool isFps)
    {
        Series = series;
        Format = format;
        this.isFps = isFps;
    }

    // Called before Top, GridValue and ValuesText are read.
    public void Refresh()
    {
        if (summaryVersion == Series.Version)
            return;
        summaryVersion = Series.Version;

        var highest = isFps ? 60f : 1f;
        for (var i = 0; i < Series.Count; i++)
            highest = Math.Max(highest, Series[i]);

        // FPS: a multiple of 30, with a grid line at half. Sim speed: a tenth, grid line at 0.50.
        Top = isFps ? (float)Math.Ceiling(highest / 30f) * 30f : (float)Math.Ceiling(highest * 10f) / 10f;
        GridValue = isFps ? Top / 2f : 0.5f;

        if (Series.Count == 0)
        {
            ValuesText = "-";
            return;
        }

        Series.Summary(out var avg, out var low);
        ValuesText = $"now {Series.Latest.ToString(Format)}   avg {avg.ToString(Format)}   low {low.ToString(Format)}";
    }

    // Samples further apart than this are a gap (a loading screen), not a slow frame.
    private const long GapTicks = 5 * TimeSpan.TicksPerSecond;

    private int pointsVersion = -1;
    private int maxPoints = -1;
    private long pointsStart, pointsEnd;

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

    private int[] counts = new int[0];

    private void Put(int p, float v)
    {
        if (v < Min[p]) Min[p] = v;
        if (v > Max[p]) Max[p] = v;
        Mean[p] += v;
        counts[p]++;
    }
}
