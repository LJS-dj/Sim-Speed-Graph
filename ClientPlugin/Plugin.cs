using System;
using System.Reflection;
using ClientPlugin.Settings;
using ClientPlugin.Settings.Layouts;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRage.Plugins;
using VRage.Utils;

// Define assembly version when compiled by Pulsar
#if !LOCAL_BUILD
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

#endif
namespace ClientPlugin;

// ReSharper disable once UnusedType.Global
public class Plugin : IPlugin
{
    public const string Name = "SimSpeedGraph";
    public static Plugin Instance { get; private set; }
    private SettingsGenerator settingsGenerator;
    private bool failed;

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining
    )]
    public void Init(object gameInstance)
    {
        Instance = this;
        Instance.settingsGenerator = new SettingsGenerator();

        // No patches: the graph is a screen of its own that draws on top of everything
        // and never takes input.
        MyGuiSandbox.AddScreen(new GraphOverlay());
    }

    public void Dispose()
    {
        Instance = null;
    }

    public void Update()
    {
        if (failed)
            return;

        try
        {
            StatsHistory.Update();

            var input = MyInput.Static;
            if (input != null && Config.Current.ToggleKey.HasPressed(input))
                GraphOverlay.Visible = !GraphOverlay.Visible;
        }
        catch (Exception e)
        {
            // Stop for the rest of the session rather than throwing every frame.
            failed = true;
            GraphOverlay.Visible = false;
            MyLog.Default.WriteLine($"{Name}: stopped after an error: {e}");
        }
    }

    // ReSharper disable once UnusedMember.Global
    public void OpenConfigDialog()
    {
        Instance.settingsGenerator.SetLayout<Simple>();
        MyGuiSandbox.AddScreen(Instance.settingsGenerator.Dialog);
    }
}
