using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using ClientPlugin.Settings;
using ClientPlugin.Settings.Elements;
using ClientPlugin.Settings.Tools;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRage.Utils;
using VRageMath;

namespace ClientPlugin;

public class Config : INotifyPropertyChanged
{
    #region Options

    private bool toggleWithBrackets = true;
    private bool closeWithEscape = true;
    private Binding extraToggleKey = new Binding(MyKeys.None);
    private int historyMinutes = 45;
    private float scale = 1f;
    private bool hideWithHud;
    private bool showFps = true;
    private bool showClientSim = true;
    private bool showServerSim = true;
    private bool writeLog;
    private int keepLogDays = 7;

    #endregion

    #region User interface

    public readonly string Title = "Sim Speed Graph";

    [Separator("Opening the graph")]
    [Checkbox(label: "[ and ] together", description: "Press [ and ] at the same time (no Ctrl, Alt or Shift) to show or hide the graph, in a world or on the menus")]
    public bool ToggleWithBrackets
    {
        get => toggleWithBrackets;
        set => SetField(ref toggleWithBrackets, value);
    }

    [Checkbox(label: "Esc closes the graph", description: "Esc closes the graph when it is open, instead of opening the game's menu")]
    public bool CloseWithEscape
    {
        get => closeWithEscape;
        set => SetField(ref closeWithEscape, value);
    }

    [Keybind(label: "Other key", description: "An extra key to show or hide the graph, if you want one. Right click to unbind.")]
    public Binding ExtraToggleKey
    {
        get => extraToggleKey;
        set => SetField(ref extraToggleKey, value);
    }

    [Button(label: "Show or hide the graph now", description: "Same as pressing [ and ] together")]
    public void ToggleGraph()
    {
        GraphOverlay.Visible = !GraphOverlay.Visible;
    }

    [Separator("Graph")]
    [Slider(1f, 60f, 1f, SliderAttribute.SliderType.Integer, label: "History", description: "How far back the graph goes", unit: "min")]
    public int HistoryMinutes
    {
        get => historyMinutes;
        set => SetField(ref historyMinutes, value);
    }

    // Written into SimSpeedGraph.cfg just above <Scale>, for anyone editing the file by hand.
    // The settings slider stops at 2; a larger value typed into the file is used as it is.
    [XmlAnyElement("ScaleNote")]
    public XmlComment ScaleNote
    {
        get => new XmlDocument().CreateComment(
            " Scale is the text size, 0.5 to 2 in the settings. Above 2 the text can get too big to fit: " +
            "labels overlap, the numbers run off the screen and the charts get squeezed. ");
        set { }
    }

    [Slider(0.5f, 2f, 0.1f, SliderAttribute.SliderType.Float, label: "Size", description: "Text size")]
    public float Scale
    {
        get => scale;
        set => SetField(ref scale, value);
    }

    [Checkbox(label: "Hide with the HUD", description: "Hide the graph while the HUD is hidden in a world (Tab)")]
    public bool HideWithHud
    {
        get => hideWithHud;
        set => SetField(ref hideWithHud, value);
    }

    [Separator("Charts")]
    [Checkbox(label: "FPS", description: "Frames per second drawn by this game")]
    public bool ShowFps
    {
        get => showFps;
        set => SetField(ref showFps, value);
    }

    [Checkbox(label: "Client sim speed", description: "Simulation speed of this game (1.00 is full speed)")]
    public bool ShowClientSim
    {
        get => showClientSim;
        set => SetField(ref showClientSim, value);
    }

    [Checkbox(label: "Server sim speed", description: "Simulation speed the server reports, when joined to a server (1.00 is full speed)")]
    public bool ShowServerSim
    {
        get => showServerSim;
        set => SetField(ref showServerSim, value);
    }

    [Separator("Log file")]
    [Checkbox(label: "Save a log", description: "Writes FPS and both sim speeds once a second to a CSV file, with the same timestamps as the game's log")]
    public bool WriteLog
    {
        get => writeLog;
        set => SetField(ref writeLog, value);
    }

    [Slider(1f, 30f, 1f, SliderAttribute.SliderType.Integer, label: "Keep logs for", description: "Log files older than this are deleted when the game starts", unit: "days")]
    public int KeepLogDays
    {
        get => keepLogDays;
        set => SetField(ref keepLogDays, value);
    }

    // The settings screen calls button methods without a Config instance (the template binds
    // them to null), so they must only use Config.Current, never this instance's members.
    [Button(label: "Where are the logs?", description: "Shows the folder the log files are saved in")]
    public void ShowLogFolder()
    {
        try
        {
            MyGuiSandbox.AddScreen(
                MyGuiSandbox.CreateMessageBox(
                    MyMessageBoxStyleEnum.Info,
                    buttonType: MyMessageBoxButtonsType.OK,
                    messageText: new StringBuilder(
                        $"Log files are saved in:\n{PerfLog.Folder}\n\nOne file per game start, named {PerfLog.FilePrefix}<date>_<time>{PerfLog.FileExtension}. " +
                        $"Files older than {Current.KeepLogDays} days are deleted when the game starts."),
                    messageCaption: new StringBuilder("Sim Speed Graph logs"),
                    size: new Vector2(0.6f, 0.5f)
                )
            );
        }
        catch (Exception e)
        {
            // A button must never take the game down.
            MyLog.Default.WriteLine($"{Plugin.Name}: showing the log folder failed: {e}");
        }
    }

    #endregion

    #region Property change notification boilerplate

    public static readonly Config Default = new Config();
    public static readonly Config Current = ConfigStorage.Load();

    public event PropertyChangedEventHandler PropertyChanged;

    protected virtual void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    #endregion
}
