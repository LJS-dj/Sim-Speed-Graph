using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Sandbox.Game.Gui;
using SpaceEngineers.Game.GUI;
using VRage.Input;
using VRage.Utils;

namespace ClientPlugin;

// Esc closes the graph first. The graph never takes input, so the game sees that Esc too: in a
// world it would open the pause menu, in the chat it would close the chat, and on the main menu
// it would ask whether to exit the game. The patches below skip that for the one press that
// closed the graph, and do nothing otherwise; the next Esc, however quick, does the game's usual
// thing. In other menus (terminal, inventory, ...) Esc closes the graph and that menu, as the
// menu handles Esc itself.
internal static class EscapeClose
{
    // The Esc press that closed the graph. It stays set until a frame sees Esc up, so only that
    // press is skipped, not a quick second one.
    private static bool closingPress;

    // When Esc last closed the graph (Stopwatch timestamp). A fail-safe: if nothing sees Esc go
    // up (the plugin stopped updating after an error), the skip still ends after a second.
    private static long closedAt;

    // Each patch on its own, so one that no longer fits the game (after a game update) leaves the
    // others working. The log says which Esc case then does the game's usual thing as well.
    public static void Patch(Harmony harmony)
    {
        Apply(harmony, typeof(GamePlayEscapePatch), "in a world Esc will also open the pause menu");
        Apply(harmony, typeof(MainMenuEscapePatch), "on the main menu Esc will also ask whether to exit the game");
        Apply(harmony, typeof(ChatEscapePatch), "in the chat Esc will also close the chat");
    }

    private static void Apply(Harmony harmony, Type patch, string otherwise)
    {
        try
        {
            harmony.CreateClassProcessor(patch).Patch();
        }
        catch (Exception e)
        {
            MyLog.Default.WriteLine($"{Plugin.Name}: could not patch {patch.Name}, {otherwise}: {e}");
        }
    }

    // Called every frame from Plugin.Update.
    public static void Update(IMyInput input)
    {
        Released(input);
        if (GraphOverlay.Visible && Config.Current.CloseWithEscape && input.IsNewKeyPressed(MyKeys.Escape))
            Close();
    }

    // True for the Esc press that closes the graph: the patched game method then skips its own Esc
    // action. Plugins may be updated before or after the screens handle input, so both orders are
    // covered: whichever sees the press first closes the graph, and the other sees closingPress.
    public static bool Consume()
    {
        var input = MyInput.Static;
        if (input == null)
            return false;

        Released(input);
        if (!Config.Current.CloseWithEscape || !input.IsNewKeyPressed(MyKeys.Escape))
            return false;

        if (GraphOverlay.Visible)
        {
            Close();
            return true;
        }

        return closingPress && Stopwatch.GetTimestamp() - closedAt < Stopwatch.Frequency;
    }

    private static void Released(IMyInput input)
    {
        if (closingPress && !input.IsKeyPress(MyKeys.Escape))
            closingPress = false;
    }

    private static void Close()
    {
        GraphOverlay.Visible = false;
        closingPress = true;
        closedAt = Stopwatch.GetTimestamp();
    }
}

// In a world: Esc opens the pause menu here. Skipped for the press that closes the graph.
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

// The chat line: Esc closes it here. Skipped for the press that closes the graph, so the chat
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
        MyLog.Default.WriteLine($"{Plugin.Name}: chat screen not found, Esc in the chat will close the graph and the chat");
        return false;
    }

    private static bool Prefix() => !EscapeClose.Consume();
}
