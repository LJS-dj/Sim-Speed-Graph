using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Sandbox.Engine.Multiplayer;
using Sandbox.Engine.Physics;
using Sandbox.Engine.Utils;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;

namespace ClientPlugin;

// A fixed-size ring of samples, oldest first. Each sample keeps the local time it was
// taken at (DateTime ticks), the same clock the game's log uses for its timestamps.
internal sealed class Series
{
    private float[] values;
    private long[] times;
    private int start;

    public int Count { get; private set; }

    // Goes up on every change, so the graph only recomputes when there is new data.
    public int Version { get; private set; }

    public Series(int capacity)
    {
        values = new float[Math.Max(1, capacity)];
        times = new long[values.Length];
    }

    public float this[int index] => values[(start + index) % values.Length];

    public long Time(int index) => times[(start + index) % times.Length];

    public float Latest => Count == 0 ? float.NaN : this[Count - 1];

    public long LatestTime => Count == 0 ? 0 : Time(Count - 1);

    public void Add(float value, long time)
    {
        int slot;
        if (Count < values.Length)
        {
            slot = (start + Count) % values.Length;
            Count++;
        }
        else
        {
            slot = start;
            start = (start + 1) % values.Length;
        }

        values[slot] = value;
        times[slot] = time;
        Version++;
    }

    public void Clear()
    {
        start = 0;
        Count = 0;
        Version++;
    }

    // Moves every sample's time by the given ticks, for when the computer's clock was set back.
    public void Shift(long ticks)
    {
        for (var i = 0; i < times.Length; i++)
            times[i] += ticks;
        Version++;
    }

    // Keeps the newest samples that still fit.
    public void Resize(int capacity)
    {
        capacity = Math.Max(1, capacity);
        if (capacity == values.Length)
            return;

        var keep = Math.Min(Count, capacity);
        var resizedValues = new float[capacity];
        var resizedTimes = new long[capacity];
        for (var i = 0; i < keep; i++)
        {
            resizedValues[i] = this[Count - keep + i];
            resizedTimes[i] = Time(Count - keep + i);
        }

        values = resizedValues;
        times = resizedTimes;
        start = 0;
        Count = keep;
        Version++;
    }

    // Average and lowest value over the stored samples.
    public void Summary(out float average, out float lowest)
    {
        average = float.NaN;
        lowest = float.NaN;
        if (Count == 0)
            return;

        double sum = 0;
        var min = float.MaxValue;
        for (var i = 0; i < Count; i++)
        {
            var v = this[i];
            sum += v;
            if (v < min)
                min = v;
        }

        average = (float)(sum / Count);
        lowest = min;
    }
}

// A moment worth marking on the graph: a world loaded or left, or the clock set back.
internal readonly struct GraphEvent
{
    public readonly long Time;
    public readonly string Text;
    public readonly bool IsLoad;

    public GraphEvent(long time, string text, bool isLoad = false)
    {
        Time = time;
        Text = text;
        IsLoad = isLoad;
    }

    public GraphEvent Shifted(long ticks) => new(Time + ticks, Text, IsLoad);
}

// Samples FPS, the client's sim speed and the server's sim speed a few times a second
// on the main thread, so the history is there when the graph is opened.
internal static class StatsHistory
{
    public const double SampleSeconds = 0.25;

    // Loading a world drags the sim speed (and FPS) down while it settles. Samples this soon
    // after a load are still drawn, but left out of the avg / min / 1% low / "under" numbers.
    public const long SettleTicks = 30 * TimeSpan.TicksPerSecond;

    // The clock going back by more than this is marked on the graph and noted in the log.
    private const long ClockNoteTicks = 10 * TimeSpan.TicksPerSecond;

    public static readonly Series Fps = new(Capacity());
    public static readonly Series ClientSim = new(Capacity());
    public static readonly Series ServerSim = new(Capacity());

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static double nextSample;
    private static MySession lastSession;
    private static long lastTime;

    // World loads and leaves, oldest first, for markers on the graph.
    public static readonly List<GraphEvent> Events = new();

    // "Alpha (joined a server)", or "Main menu".
    public static string WorldText { get; private set; } = "Main menu";

    // Joined to someone else's server: only then is there a separate server sim speed.
    // In single player and when hosting, the server is this game.
    public static bool HasRemoteServer => MyMultiplayer.Static != null && !MyMultiplayer.Static.IsServer;

    public static bool InWorld => MySession.Static != null;

    public static int HistoryMinutes => Math.Max(1, Math.Min(120, Config.Current.HistoryMinutes));

    // True when the sample time falls in the settling time after a world load.
    // loadIndex walks Events forward; start it at 0 and pass samples in time order.
    public static bool Settling(long time, ref int loadIndex)
    {
        // Step past markers that aren't loads, and loads whose settling time is over.
        while (loadIndex < Events.Count &&
               (!Events[loadIndex].IsLoad || Events[loadIndex].Time + SettleTicks <= time))
            loadIndex++;

        return loadIndex < Events.Count && Events[loadIndex].Time <= time;
    }

    private static int Capacity() => (int)Math.Ceiling(HistoryMinutes * 60 / SampleSeconds);

    // Called every frame from Plugin.Update.
    public static void Update()
    {
        var now = Clock.Elapsed.TotalSeconds;
        if (now < nextSample)
            return;

        // After a long hitch, don't try to catch up with a burst of samples.
        nextSample = now - nextSample > 1.0 ? now + SampleSeconds : nextSample + SampleSeconds;

        // Local time, as in the game's log.
        Sample(DateTime.Now.Ticks);
    }

    // Takes one sample of everything, stamped with the given local time (DateTime ticks).
    internal static void Sample(long time)
    {
        var capacity = Capacity();
        Fps.Resize(capacity);
        ClientSim.Resize(capacity);
        ServerSim.Resize(capacity);

        if (time < lastTime)
            ClockSetBack(time);
        lastTime = time;

        // A new world, or back on the main menu: the old world's sim speeds no longer apply.
        var session = MySession.Static;
        if (!ReferenceEquals(session, lastSession))
        {
            ClientSim.Clear();
            ServerSim.Clear();
            WorldText = session != null ? $"{WorldName(session)} ({Mode()})" : "Main menu";
            PerfLog.Note(time, session != null ? $"World loaded: {WorldText}" : "Left the world");
            Events.Add(new GraphEvent(time, session != null ? $"Loaded {WorldText}" : "Left the world", session != null));
            lastSession = session;
        }

        var fps = MyFpsManager.GetFps();
        var clientSim = float.NaN;
        var serverSim = float.NaN;

        Fps.Add(fps, time);

        // Markers older than the history are no longer on the graph.
        while (Events.Count > 0 && (Events.Count > 200 || Events[0].Time < Fps.Time(0)))
            Events.RemoveAt(0);

        if (session != null)
        {
            clientSim = MyPhysics.SimulationRatio;
            ClientSim.Add(clientSim, time);

            if (HasRemoteServer)
            {
                serverSim = Sync.ServerSimulationRatio;
                ServerSim.Add(serverSim, time);
            }
            else
            {
                ServerSim.Clear();
            }
        }

        PerfLog.Add(time, fps, clientSim, serverSim);
    }

    // The computer's clock went back: daylight saving time ended, or it was set by hand or synced.
    // The history moves back with it, so the samples stay in time order and the graph and the log
    // carry on at once instead of waiting for the clock to catch up. A step back of more than
    // ClockNoteTicks gets a marker and a log note; smaller ones are clock syncs.
    private static void ClockSetBack(long time)
    {
        var shift = time - lastTime;
        Fps.Shift(shift);
        ClientSim.Shift(shift);
        ServerSim.Shift(shift);
        for (var i = 0; i < Events.Count; i++)
            Events[i] = Events[i].Shifted(shift);

        if (-shift < ClockNoteTicks)
            return;

        var back = TimeSpan.FromTicks(-shift);
        var text = back.TotalMinutes >= 1
            ? $"Clock set back {(int)Math.Round(back.TotalMinutes)} min"
            : $"Clock set back {(int)Math.Round(back.TotalSeconds)} s";
        PerfLog.Note(time, $"{text} (was {new DateTime(lastTime).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)})");
        Events.Add(new GraphEvent(time, text));
    }

    private static string WorldName(MySession session)
    {
        try
        {
            return string.IsNullOrEmpty(session.Name) ? "unnamed" : session.Name;
        }
        catch
        {
            return "unknown";
        }
    }

    private static string Mode()
    {
        if (MyMultiplayer.Static == null)
            return "single player";
        return MyMultiplayer.Static.IsServer ? "hosting" : "joined a server";
    }
}
