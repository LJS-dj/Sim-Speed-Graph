# Sim Speed Graph

A Space Engineers client plugin for [Pulsar](https://github.com/SpaceGT/Pulsar). Press **Ctrl+Alt+G** to show or hide a small panel with live graphs of:

- **FPS**: frames per second drawn by your game
- **Client sim speed**: how fast your game is simulating the world (1.00 is full speed)
- **Server sim speed**: the simulation speed the server reports, when you're joined to a server

Each graph shows the current value, the average and the lowest value over the history (two minutes by default). The plugin records in the background from the moment the game starts, so the graph already has history when you open it.

The panel never takes the mouse or keyboard, so you keep playing while it's open. It works in a world and on the main menu (FPS only there).

## Settings

Plugins menu → Sim Speed Graph:

- Show or hide key (Ctrl+Alt+G). Ctrl, Alt and Shift must match the binding. Right click to unbind.
- Show or hide the graph now (button)
- History, 30 to 300 s (120 s)
- Size, 0.5 to 2 (1)
- Screen corner (top right)
- Hide with the HUD (off): hides the panel while the HUD is hidden in a world
- Which charts to show: FPS, client sim speed, server sim speed (all on)

## Notes

- **Single player and hosting**: the server is your own game, so there is no separate server value. The server chart says so instead of repeating the client line.
- **Lowest values stay visible**: when the history has more samples than the graph has pixels, each point shows the lowest sample it covers, so a short drop still shows up.
- Changing worlds clears the sim speed history. The FPS history carries on.

## How it works

- `StatsHistory.cs` samples four times a second on the main thread, from `Plugin.Update`:
  - FPS from `MyFpsManager.GetFps()`
  - client sim speed from `MyPhysics.SimulationRatio`
  - server sim speed from `Sync.ServerSimulationRatio`, only when joined to someone else's server (`MyMultiplayer.Static` exists and isn't the server)
- `GraphOverlay.cs` is a top-most debug screen that never takes focus or input, like the one the FPS Counter plugin uses. The game restores those screens after it closes all screens, for example on loading a world. It draws plain rectangles and text with `MyGuiManager`.
- No Harmony patches.
- If drawing ever fails, the panel hides itself and the error goes to the game log instead of breaking the game.

## Building

This project uses the [client plugin template](https://github.com/CometWorks/client-plugin-template). Set `Bin64` and `Pulsar` in `Directory.Build.props.user`, then build it. The build deploys the plugin to Pulsar's `Local` folder. You can also add this folder in Pulsar as a Development Folder and let Pulsar compile it.

## Status

Prototype. Not tested in game yet.
