using System;
using System.Diagnostics;
using Sandbox.Engine.Multiplayer;
using Sandbox.Engine.Physics;
using Sandbox.Engine.Utils;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;

namespace ClientPlugin;

// A fixed-size ring of samples, oldest first.
internal sealed class Series
{
    private float[] values;
    private int start;

    public int Count { get; private set; }

    // Goes up on every change, so the graph only recomputes when there is new data.
    public int Version { get; private set; }

    public Series(int capacity)
    {
        values = new float[Math.Max(1, capacity)];
    }

    public float this[int index] => values[(start + index) % values.Length];

    public float Latest => Count == 0 ? float.NaN : this[Count - 1];

    public void Add(float value)
    {
        if (Count < values.Length)
        {
            values[(start + Count) % values.Length] = value;
            Count++;
        }
        else
        {
            values[start] = value;
            start = (start + 1) % values.Length;
        }

        Version++;
    }

    public void Clear()
    {
        start = 0;
        Count = 0;
        Version++;
    }

    // Keeps the newest samples that still fit.
    public void Resize(int capacity)
    {
        capacity = Math.Max(1, capacity);
        if (capacity == values.Length)
            return;

        var keep = Math.Min(Count, capacity);
        var resized = new float[capacity];
        for (var i = 0; i < keep; i++)
            resized[i] = this[Count - keep + i];

        values = resized;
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

// Samples FPS, the client's sim speed and the server's sim speed a few times a second
// on the main thread, so the history is there when the graph is opened.
internal static class StatsHistory
{
    public const double SampleSeconds = 0.25;

    public static readonly Series Fps = new(Capacity());
    public static readonly Series ClientSim = new(Capacity());
    public static readonly Series ServerSim = new(Capacity());

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static double nextSample;
    private static MySession lastSession;

    // Joined to someone else's server: only then is there a separate server sim speed.
    // In single player and when hosting, the server is this game.
    public static bool HasRemoteServer => MyMultiplayer.Static != null && !MyMultiplayer.Static.IsServer;

    public static bool InWorld => MySession.Static != null;

    private static int Capacity() =>
        (int)Math.Ceiling(Math.Max(1, Math.Min(120, Config.Current.HistoryMinutes)) * 60 / SampleSeconds);

    // Called every frame from Plugin.Update.
    public static void Update()
    {
        var now = Clock.Elapsed.TotalSeconds;
        if (now < nextSample)
            return;

        // After a long hitch, don't try to catch up with a burst of samples.
        nextSample = now - nextSample > 1.0 ? now + SampleSeconds : nextSample + SampleSeconds;

        var capacity = Capacity();
        Fps.Resize(capacity);
        ClientSim.Resize(capacity);
        ServerSim.Resize(capacity);

        // A new world, or back on the main menu: the old world's sim speeds no longer apply.
        var session = MySession.Static;
        if (!ReferenceEquals(session, lastSession))
        {
            ClientSim.Clear();
            ServerSim.Clear();
            lastSession = session;
        }

        Fps.Add(MyFpsManager.GetFps());

        if (session == null)
            return;

        ClientSim.Add(MyPhysics.SimulationRatio);

        if (HasRemoteServer)
            ServerSim.Add(Sync.ServerSimulationRatio);
        else
            ServerSim.Clear();
    }
}
