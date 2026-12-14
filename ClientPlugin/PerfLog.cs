using System;
using System.Globalization;
using System.IO;
using System.Text;
using VRage.FileSystem;
using VRage.Utils;

namespace ClientPlugin;

// Optional CSV log of the graph's data: one line per second with the average FPS, client
// and server sim speed over that second, plus a line when a world is loaded or left.
// Times are local, in the same format as the game's log, so the two can be matched up.
// Files older than the configured number of days are deleted when the game starts.
internal static class PerfLog
{
    public const string FilePrefix = "SimSpeedGraph_";
    public const string FileExtension = ".csv";
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";
    private static readonly long FlushTicks = 10 * TimeSpan.TicksPerSecond;

    public static string Folder => Path.Combine(MyFileSystem.UserDataPath, "Storage", Plugin.Name);

    public static string CurrentFile { get; private set; }

    private static StreamWriter writer;
    private static bool failed;
    private static long lastFlush;

    // The second being collected.
    private static long second = -1;
    private static int count, clientCount, serverCount;
    private static double fpsSum, clientSum, serverSum;

    // Called for every sample (four times a second). NaN means no value (not in a world, or
    // not joined to a server).
    public static void Add(long time, float fps, float clientSim, float serverSim)
    {
        if (!Open(time, noteWorld: true))
            return;

        var thisSecond = time / TimeSpan.TicksPerSecond;
        if (thisSecond != second)
        {
            WriteSecond();
            second = thisSecond;
        }

        count++;
        fpsSum += fps;
        if (!float.IsNaN(clientSim))
        {
            clientCount++;
            clientSum += clientSim;
        }

        if (!float.IsNaN(serverSim))
        {
            serverCount++;
            serverSum += serverSim;
        }

        // Every 10 seconds, and right away when the clock was set back.
        if (time - lastFlush >= FlushTicks || time < lastFlush)
        {
            lastFlush = time;
            Try(() => writer.Flush());
        }
    }

    // A line with just a note, such as "World loaded: Alien Planet (single player)".
    public static void Note(long time, string note)
    {
        if (!Open(time, noteWorld: false))
            return;

        WriteSecond();
        Try(() => writer.WriteLine($"{new DateTime(time).ToString(TimeFormat, CultureInfo.InvariantCulture)},,,,{Quote(note)}"));
    }

    // Writes what is pending and closes the file. Also used when the option is turned off.
    public static void Close()
    {
        if (writer == null)
            return;

        WriteSecond();
        Try(() => writer.Dispose());
        writer = null;
        CurrentFile = null;
    }

    // Deletes this plugin's own log files (SimSpeedGraph_*.csv in its folder) last written
    // more than the given number of days ago. Returns how many were deleted.
    public static int DeleteOld(int days)
    {
        var folder = Folder;
        if (!Directory.Exists(folder))
            return 0;

        var cutoff = DateTime.Now.AddDays(-Math.Max(1, days));
        var deleted = 0;
        foreach (var file in Directory.GetFiles(folder, FilePrefix + "*" + FileExtension))
        {
            try
            {
                if (string.Equals(file, CurrentFile, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                    deleted++;
                }
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLine($"{Plugin.Name}: could not delete old log {file}: {e.Message}");
            }
        }

        if (deleted > 0)
            MyLog.Default.WriteLine($"{Plugin.Name}: deleted {deleted} log file(s) older than {Math.Max(1, days)} days from {folder}");

        return deleted;
    }

    // Opens a new file when logging is on and none is open; closes it when logging is off.
    // A log started in a world says which one (unless a world load note follows anyway).
    private static bool Open(long time, bool noteWorld)
    {
        if (!Config.Current.WriteLog)
        {
            Close();
            return false;
        }

        if (writer != null)
            return true;

        if (failed)
            return false;

        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, FilePrefix + new DateTime(time).ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + FileExtension);
            writer = new StreamWriter(path, append: true, new UTF8Encoding(false));
            CurrentFile = path;
            lastFlush = time;
            second = -1;
            ResetSecond();
            writer.WriteLine("time,fps,client_sim,server_sim,note");
            var stamp = new DateTime(time).ToString(TimeFormat, CultureInfo.InvariantCulture);
            writer.WriteLine($"{stamp},,,,Log started");
            if (noteWorld && StatsHistory.InWorld)
                writer.WriteLine($"{stamp},,,,{Quote("In world: " + StatsHistory.WorldText)}");
            MyLog.Default.WriteLine($"{Plugin.Name}: writing a log to {path}");
            return true;
        }
        catch (Exception e)
        {
            // Don't retry every sample; the game log says why.
            failed = true;
            writer = null;
            CurrentFile = null;
            MyLog.Default.WriteLine($"{Plugin.Name}: could not open a log file in {Folder}, not logging: {e.Message}");
            return false;
        }
    }

    private static void WriteSecond()
    {
        if (writer == null || second < 0 || count == 0)
        {
            ResetSecond();
            return;
        }

        var line = new StringBuilder(64);
        line.Append(new DateTime(second * TimeSpan.TicksPerSecond).ToString(TimeFormat, CultureInfo.InvariantCulture));
        line.Append(',').Append((fpsSum / count).ToString("0", CultureInfo.InvariantCulture));
        line.Append(',');
        if (clientCount > 0)
            line.Append((clientSum / clientCount).ToString("0.00", CultureInfo.InvariantCulture));
        line.Append(',');
        if (serverCount > 0)
            line.Append((serverSum / serverCount).ToString("0.00", CultureInfo.InvariantCulture));
        line.Append(',');

        var text = line.ToString();
        Try(() => writer.WriteLine(text));
        ResetSecond();
    }

    private static void ResetSecond()
    {
        count = clientCount = serverCount = 0;
        fpsSum = clientSum = serverSum = 0;
    }

    private static string Quote(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        if (text.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0)
            return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    // A write error (disk full, file locked) stops logging for this session instead of
    // throwing every second.
    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            failed = true;
            MyLog.Default.WriteLine($"{Plugin.Name}: writing the log failed, not logging any more: {e.Message}");
            try { writer?.Dispose(); } catch { /* already failing */ }
            writer = null;
            CurrentFile = null;
        }
    }
}
