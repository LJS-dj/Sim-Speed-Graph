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

        Text($"Performance, last {config.HistorySeconds} s", x + pad, y + pad, textScale, TextColor);

        var cx = x + pad;
        var cw = width - 2 * pad;
        var cy = y + pad + header;
        var thickness = Px(2);

        if (showFps)
        {
            StatsHistory.Fps.Summary(out var avg, out var low);
            var top = FpsTop(StatsHistory.Fps);
            Chart("FPS", StatsHistory.Fps, FpsColor, top, top / 2f, "0", avg, low, null,
                cx, cy, cw, header, chartHeight, thickness, textScale, smallHeight);
            cy += header + chartHeight + gap;
        }

        if (showClient)
        {
            StatsHistory.ClientSim.Summary(out var avg, out var low);
            var note = StatsHistory.InWorld ? null : "Not in a world";
            Chart("Client sim speed", StatsHistory.ClientSim, ClientSimColor, SimTop(StatsHistory.ClientSim), 0.5f, "0.00", avg, low, note,
                cx, cy, cw, header, chartHeight, thickness, textScale, smallHeight);
            cy += header + chartHeight + gap;
        }

        if (showServer)
        {
            StatsHistory.ServerSim.Summary(out var avg, out var low);
            string note = null;
            if (!StatsHistory.InWorld)
                note = "Not in a world";
            else if (!StatsHistory.HasRemoteServer)
                note = "Single player or hosting: same as client";
            Chart("Server sim speed", StatsHistory.ServerSim, ServerSimColor, SimTop(StatsHistory.ServerSim), 0.5f, "0.00", avg, low, note,
                cx, cy, cw, header, chartHeight, thickness, textScale, smallHeight);
        }
    }

    private static float FpsTop(Series series)
    {
        var max = 60f;
        for (var i = 0; i < series.Count; i++)
            max = Math.Max(max, series[i]);
        return (float)Math.Ceiling(max / 30f) * 30f;
    }

    private static float SimTop(Series series)
    {
        var max = 1f;
        for (var i = 0; i < series.Count; i++)
            max = Math.Max(max, series[i]);
        return (float)Math.Ceiling(max * 10f) / 10f;
    }

    private static void Chart(string title, Series series, Color color, float top, float gridValue, string format,
        float avg, float low, string note, int x, int y, int w, int headerHeight, int h, int thickness, float textScale, int smallHeight)
    {
        var current = series.Latest;
        var values = series.Count == 0
            ? "-"
            : $"now {current.ToString(format)}   avg {avg.ToString(format)}   low {low.ToString(format)}";
        Text(title, x, y, textScale, color);
        Text(values, x + w, y, textScale, TextColor, MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_TOP);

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

        // One point per two pixels at most; each point keeps the lowest sample it covers,
        // so short drops still show on a long history.
        var points = Math.Min(series.Count, Math.Max(2, plotW / 2));
        var perPoint = series.Count / (double)points;
        var stepX = plotW / (double)(points - 1);

        var prevX = plotX;
        var prevY = Y(Lowest(series, 0, perPoint));
        for (var p = 1; p < points; p++)
        {
            var px = plotX + (int)Math.Round(p * stepX);
            var py = Y(Lowest(series, p, perPoint));

            // Step line: across at the previous value, then up or down to the new one.
            Rect(prevX, prevY, Math.Max(thickness, px - prevX), thickness, color);
            Rect(px, Math.Min(prevY, py), thickness, Math.Abs(py - prevY) + thickness, color);

            prevX = px;
            prevY = py;
        }
    }

    private static float Lowest(Series series, int point, double perPoint)
    {
        var from = (int)(point * perPoint);
        var to = Math.Max(from + 1, (int)((point + 1) * perPoint));
        to = Math.Min(to, series.Count);
        var min = float.MaxValue;
        for (var i = from; i < to; i++)
            min = Math.Min(min, series[i]);
        return min == float.MaxValue ? series[series.Count - 1] : min;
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
