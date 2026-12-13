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
        var lineHeight = LineHeight(textScale);
        var smallHeight = LineHeight(textScale * 0.8f);

        var pad = Px(10);
        var header = lineHeight + Px(4);
        var chartHeight = Px(80);
        var gap = Px(8);
        var width = Px(440);
        var height = pad + header + charts * (header + chartHeight + gap) - gap + pad;
        var margin = Px(12);

        var right = config.Corner is PanelCorner.TopRight or PanelCorner.BottomRight;
        var bottom = config.Corner is PanelCorner.BottomRight or PanelCorner.BottomLeft;
        var x = right ? screen.X + screen.Width - width - margin : screen.X + margin;
        var y = bottom ? screen.Y + screen.Height - height - margin : screen.Y + margin;

        Rect(x, y, width, height, Background);

        Text(Title(config), x + pad, y + pad, textScale, TextColor);

        var cx = x + pad;
        var cw = width - 2 * pad;
        var cy = y + pad + header;
        var thickness = Px(2);

        if (showFps)
        {
            Chart("FPS", FpsData, FpsColor, null, cx, cy, cw, header, chartHeight, thickness, textScale, smallHeight);
            cy += header + chartHeight + gap;
        }

        if (showClient)
        {
            var note = StatsHistory.InWorld ? null : "Not in a world";
            Chart("Client sim speed", ClientSimData, ClientSimColor, note, cx, cy, cw, header, chartHeight, thickness, textScale, smallHeight);
            cy += header + chartHeight + gap;
        }

        if (showServer)
        {
            string note = null;
            if (!StatsHistory.InWorld)
                note = "Not in a world";
            else if (!StatsHistory.HasRemoteServer)
                note = "Single player or hosting: same as client";
            Chart("Server sim speed", ServerSimData, ServerSimColor, note, cx, cy, cw, header, chartHeight, thickness, textScale, smallHeight);
        }
    }

    private static void Chart(string title, ChartData data, Color color, string note,
        int x, int y, int w, int headerHeight, int h, int thickness, float textScale, int smallHeight)
    {
        data.Refresh();
        var series = data.Series;
        var format = data.Format;
        var top = data.Top;
        var gridValue = data.GridValue;
        Text(title, x, y, textScale, color);
        Text(data.ValuesText, x + w, y, textScale, TextColor, MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);

        var cy = y + headerHeight;
        Rect(x, cy, w, h, ChartBackground);

        // Axis labels go in a margin on the left, so they never cover the line.
        var labelScale = textScale * 0.8f;
        var gutter = TextWidth(top.ToString(format), labelScale) + 8;
        var plotX = x + gutter;
        var plotW = w - gutter - thickness;
        var headroom = smallHeight / 2 + 1;
        var plotTop = cy + headroom;
        var plotH = h - headroom - thickness;

        int Y(float v)
        {
            var clamped = Math.Max(0f, Math.Min(top, v));
            return plotTop + plotH - (int)Math.Round(clamped / top * plotH);
        }

        foreach (var value in new[] { top, gridValue })
        {
            var lineY = Y(value);
            Rect(plotX, lineY, plotW + thickness, 1, GridLine);
            Text(value.ToString(format), plotX - 4, lineY - smallHeight / 2, labelScale, DimText,
                MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);
        }

        if (note != null && series.Count == 0)
        {
            Text(note, plotX + plotW / 2, cy + h / 2, textScale, DimText, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER);
            return;
        }

        if (series.Count < 2)
            return;

        // At most one point per two pixels. On a long history each point covers many samples:
        // the line is their average and a faint band shows their range, so short drops
        // still show without making the whole line look like the worst moment.
        var points = data.Points(Math.Max(1, plotW / 2));
        var band = new Color(color.R, color.G, color.B, 70);

        var prevY = -1;
        for (var p = 0; p < points; p++)
        {
            var min = data.Min[p];
            var mean = data.Mean[p];
            var max = data.Max[p];
            var x0 = plotX + (int)Math.Round(p * plotW / (double)points);
            var x1 = plotX + (int)Math.Round((p + 1) * plotW / (double)points);
            var segment = Math.Max(1, x1 - x0);

            var yMin = Y(min);
            var yMax = Y(max);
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

    // "last 45 min", or while the history is still filling up, how much it holds so far.
    private static string Title(Config config)
    {
        var limit = Math.Max(1, Math.Min(120, config.HistoryMinutes));
        var held = StatsHistory.Fps.Count * StatsHistory.SampleSeconds;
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
    private int pointsVersion = -1;
    private int maxPoints = -1;
    private int points;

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

    // Splits the history into at most maxPoints buckets; returns how many.
    public int Points(int maxPoints)
    {
        var wanted = Math.Min(Series.Count, maxPoints);
        if (pointsVersion == Series.Version && this.maxPoints == maxPoints)
            return points;
        pointsVersion = Series.Version;
        this.maxPoints = maxPoints;
        points = wanted;

        if (Min.Length < points)
        {
            Min = new float[points];
            Mean = new float[points];
            Max = new float[points];
        }

        var perPoint = Series.Count / (double)Math.Max(1, points);
        for (var p = 0; p < points; p++)
        {
            var from = Math.Min((int)(p * perPoint), Series.Count - 1);
            var to = Math.Min(Math.Max(from + 1, (int)((p + 1) * perPoint)), Series.Count);
            var min = float.MaxValue;
            var max = float.MinValue;
            double sum = 0;
            for (var i = from; i < to; i++)
            {
                var v = Series[i];
                sum += v;
                if (v < min) min = v;
                if (v > max) max = v;
            }

            Min[p] = min;
            Mean[p] = (float)(sum / (to - from));
            Max[p] = max;
        }

        return points;
    }
}
