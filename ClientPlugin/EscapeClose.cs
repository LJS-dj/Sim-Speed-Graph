using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Sandbox.Game.Gui;
using SpaceEngineers.Game.GUI;
using VRage.Input;

namespace ClientPlugin;

// Esc closes the graph first. The graph never takes input, so the game sees that Esc too: in a
// world it would open the pause menu, in the chat it would close the chat, and on the main menu
// it would ask whether to exit the game. The patches below skip that for the one press that
// closed the graph, and do nothing otherwise; the next Esc does the game's usual thing.
// In other menus (terminal, inventory, ...) Esc closes the graph and that menu, as the menu
// handles Esc itself.
internal static class EscapeClose
{
    // When Esc last closed the graph (Stopwatch timestamp).
    private static long closedAt = long.MinValue / 2;

    // Called every frame from Plugin.Update.
    public static void Update(IMyInput input)
    {
        if (GraphOverlay.Visible && Config.Current.CloseWithEscape && input.IsNewKeyPressed(MyKeys.Escape))
            Close();
    }

    // True when this Esc press closes the graph, or already did this frame. Plugins may be
    // updated before or after the screens handle input, so both orders are covered: an Esc
    // press is "new" for one frame only, and the graph closed on it moments ago.
    public static bool Consume()
    {
        var input = MyInput.Static;
        if (input == null || !Config.Current.CloseWithEscape || !input.IsNewKeyPressed(MyKeys.Escape))
            return false;

        if (GraphOverlay.Visible)
        {
            Close();
            return true;
        }

        return Stopwatch.GetTimestamp() - closedAt < Stopwatch.Frequency / 5;
    }

    private static void Close()
    {
        GraphOverlay.Visible = false;
        closedAt = Stopwatch.GetTimestamp();
    }
}

// In a world: Esc opens the pause menu here. Skipped for the frame Esc closes the graph.
[HarmonyPatch(typeof(MyGuiScreenGamePlay), nameof(MyGuiScreenGamePlay.HandleUnhandledInput))]
internal static class GamePlayEscapePatch
{
    private static bool Prefix() => !EscapeClose.Consume();
}

// On the main menu: Esc asks whether to exit the game, through this method. Clicking the
// Exit button still works, as Esc is not pressed then.
[HarmonyPatch(typeof(MyGuiScreenMainMenu), "OnClickExitToWindows")]
internal static class MainMenuEscapePatch
{
    private static bool Prefix() => !EscapeClose.Consume();
}

// The chat line: Esc closes it here. Skipped for the frame Esc closes the graph, so the chat
// stays open with what was typed. The chat screen is internal to the game, hence the lookup
// by name; if it isn't found, this patch is left out and the others still apply.
[HarmonyPatch]
internal static class ChatEscapePatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method("Sandbox.Game.Gui.MyGuiScreenChat:HandleInput", new[] { typeof(bool) });

    private static bool Prepare()
    {
        if (TargetMethod() != null)
            return true;
        VRage.Utils.MyLog.Default.WriteLine($"{Plugin.Name}: chat screen not found, Esc in the chat will close the graph and the chat");
        return false;
    }

    private static bool Prefix() => !EscapeClose.Consume();
}
