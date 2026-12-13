using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClientPlugin.Settings;
using ClientPlugin.Settings.Elements;
using ClientPlugin.Settings.Tools;
using VRage.Input;

namespace ClientPlugin;

public class Config : INotifyPropertyChanged
{
    #region Options

    private Binding toggleKey = new Binding(MyKeys.G, ctrl: true, alt: true);
    private int historySeconds = 120;
    private float scale = 1f;
    private PanelCorner corner = PanelCorner.TopRight;
    private bool hideWithHud;
    private bool showFps = true;
    private bool showClientSim = true;
    private bool showServerSim = true;

    #endregion

    #region User interface

    public readonly string Title = "Sim Speed Graph";

    [Separator("Opening the graph")]
    [Keybind(label: "Show or hide key", description: "Shows or hides the graph, in a world or on the menus. Right click to unbind.")]
    public Binding ToggleKey
    {
        get => toggleKey;
        set => SetField(ref toggleKey, value);
    }

    [Button(label: "Show or hide the graph now", description: "Same as pressing the key")]
    public void ToggleGraph()
    {
        GraphOverlay.Visible = !GraphOverlay.Visible;
    }

    [Separator("Graph")]
    [Slider(30f, 300f, 10f, SliderAttribute.SliderType.Integer, label: "History", description: "How far back the graph goes", unit: "s")]
    public int HistorySeconds
    {
        get => historySeconds;
        set => SetField(ref historySeconds, value);
    }

    [Slider(0.5f, 2f, 0.1f, SliderAttribute.SliderType.Float, label: "Size", description: "Size of the graph panel")]
    public float Scale
    {
        get => scale;
        set => SetField(ref scale, value);
    }

    [Dropdown(label: "Screen corner", description: "Where the graph panel sits")]
    public PanelCorner Corner
    {
        get => corner;
        set => SetField(ref corner, value);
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
