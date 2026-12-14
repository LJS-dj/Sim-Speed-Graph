# Sim Speed Graph

A Space Engineers client plugin for [Pulsar](https://github.com/SpaceGT/Pulsar). Press **[** and **]** at the same time to show or hide live graphs of (Esc also closes them):

- **FPS**: frames per second drawn by your game
- **Client sim speed**: how fast your game is simulating the world (1.00 is full speed)
- **Server sim speed**: the simulation speed the server reports, when you're joined to a server

The history goes back 45 minutes by default (up to an hour). The plugin records in the background from the moment the game starts, so the graph already has history when you open it. The game keeps running underneath: the graph never takes the mouse, and the only key press it keeps from the game is the Esc that closes it. It works in a world and on the main menu (FPS only there).

The graph covers the screen with a nearly opaque dark background and fills it with the three charts:

- FPS: now, average, 1% low, min and max. Sim speeds: now, average, min, max, and how much of the time it was under 0.90.
- A line drawn at one point per pixel column, with a faint band behind it showing the range of the samples that point covers, so short drops still show.
- Grid lines every 0.10 for sim speed (labelled every 0.20), and in round steps for FPS.
- A tick at every minute, a taller one and a faint line up the charts at every other minute, and clock times under the bottom chart.
- A marker where a world was loaded or left, with its name, and where the computer's clock was set back.
- The current world (single player, hosting or joined a server) and the clock at the top.

Sim speed charts go up to 1.00, full speed. The game sometimes reports a little over 1.00 (1.01); that's drawn on the top line, and the numbers show the real value.

The numbers (average, min, 1% low and time under 0.90) leave out the first 30 seconds after a world loads, while the game settles. That dip is still drawn on the chart, and the log file still records it. Until those 30 seconds have passed, the numbers show "settling".

## Settings

Plugins menu → Sim Speed Graph:

- [ and ] together (on): press both brackets at the same time, without Ctrl, Alt or Shift. Ignored while you type in the chat or a text box.
- Esc closes the graph (on): Esc closes the graph first when it's open. In a world it then doesn't also open the pause menu, in the chat the chat stays open (the next Esc closes it), and on the main menu it doesn't ask whether to exit the game. Only that one press is held back: the next Esc, however quick, does the game's usual thing. In other menus (terminal, inventory, ...) Esc closes the graph and that menu together, as those menus handle Esc themselves.
- Other key (none): an extra key to show or hide the graph, if you want one. Ctrl, Alt and Shift must match the binding. Right click to unbind.
- Show or hide the graph now (button)
- History, 1 to 60 min (45 min)
- Size, 0.5 to 2 (1): text size. The config file (`Storage/SimSpeedGraph.cfg`) accepts more than 2 if you edit it by hand, but the text can then get too big to fit: labels overlap and the numbers run off the screen. The file has a note saying so above the setting.
- Hide with the HUD (off): hides the graph while the HUD is hidden in a world
- Which charts to show: FPS, client sim speed, server sim speed (all on)
- Save a log (off): see below
- Keep logs for, 1 to 30 days (7 days)
- Where are the logs? (button): shows the log folder

## Log file

Tick **Save a log** to also write the data to a CSV file, which opens in Excel, LibreOffice or any text editor. Each game start gets its own file:

`%AppData%\SpaceEngineers\Storage\SimSpeedGraph\SimSpeedGraph_2026-12-14_17-47-30.csv`

```
time,fps,client_sim,server_sim,note
2026-12-14 17:47:30,,,,Log started
2026-12-14 17:47:30,105,,,
2026-12-14 17:47:52,,,,World loaded: Alpha (joined a server)
2026-12-14 17:47:53,70,0.95,0.60,
```

- One line per second, with the average over that second. Empty sim columns mean not in a world, or no separate server (single player or hosting).
- A note line when a world is loaded or left, with its name and single player / hosting / joined a server. A log switched on while you're already in a world starts with an "In world: …" line naming it.
- A note line when the computer's clock is set back by more than 10 seconds, for example when daylight saving time ends: `Clock set back 60 min (was 2026-10-25 02:59:59)`. The lines after it carry on with the new time, so times in that file can repeat.
- The times use the same clock and format as the game's own log (`SpaceEngineers_*.log`), so a slow moment can be looked up there.
- About 130 KB per hour of play. The file is written every 10 seconds, so a crash loses at most the last 10 seconds.
- **Cleanup:** when the game starts, log files older than the "Keep logs for" setting are deleted (7 days by default), also when logging is off. Only this plugin's own log files (`SimSpeedGraph_*.csv` in that folder) are ever deleted.
- If the folder can't be written, the plugin stops logging for that game session and says why in the game log.

## Notes

- **[ and ] are also the game's Switch left / Switch right** in the default controls. Pressing both runs one of each, so they cancel out, but you may see the selection flick. If that bothers you, turn the bracket option off and set another key.

- **Single player and hosting**: the server is your own game, so there is no separate server value. The server chart says so instead of repeating the client line.
- **Long histories**: 45 minutes is about 10,800 samples per chart, many more than the graph has pixels. Each point then shows the average of the samples it covers as the line, and their lowest-to-highest range as a faint band, so a short drop still shows up without dragging the whole line down.
- **Time axis on the log's clock**: every sample is stamped with your computer's local time, the same clock the game uses for the timestamps in its log (`SpaceEngineers_*.log`). Each chart has a small tick at every whole minute, and every other tick (the even minutes) is taller. Clock times (`HH:mm`) go under the bottom chart on the tall ticks: on each one when there is room, otherwise every 10 minutes or so on round times. To find what happened at a dip, look up that time in the log. If the clock is set back (daylight saving time ends, or it's changed by hand or synced), the history moves back with it so the line carries on; a step of more than 10 seconds gets a "Clock set back" marker and a note in the log file. A clock set forward leaves a gap, as a pause would.
- **Loading screens show as gaps**: the game doesn't run plugins while it loads, so there are no samples then. More than 5 seconds without samples leaves a gap in the line instead of joining across it.
- Until the history has filled up, the graph stretches what it has across its width. The title says how much that is, for example "last 2 min (fills up to 45 min)".
- The per-pixel values are worked out again only when a new sample arrives (four times a second), not every frame.
- Changing worlds clears the sim speed history. The FPS history carries on.

## How it works

- `StatsHistory.cs` samples four times a second on the main thread, from `Plugin.Update`, and stamps each sample with `DateTime.Now` (local time, as in the game log):
  - FPS from `MyFpsManager.GetFps()`
  - client sim speed from `MyPhysics.SimulationRatio`
  - server sim speed from `Sync.ServerSimulationRatio`, only when joined to someone else's server (`MyMultiplayer.Static` exists and isn't the server)
- `GraphOverlay.cs` is a top-most debug screen that never takes focus or input, like the one the FPS Counter plugin uses. The game restores those screens after it closes all screens, for example on loading a world. It draws plain rectangles and text with `MyGuiManager`.
- Three Harmony prefixes, all in `EscapeClose.cs`: `MyGuiScreenGamePlay.HandleUnhandledInput` (where Esc opens the pause menu), `MyGuiScreenChat.HandleInput` (where Esc closes the chat; the screen is internal, so it's looked up by name and left out if missing) and `MyGuiScreenMainMenu.OnClickExitToWindows` (where Esc on the main menu asks to exit). They skip the original only for the Esc press that closes the graph. Each one is applied on its own: if one no longer fits the game (after a game update), the game log says which (`SimSpeedGraph: could not patch …`), the others still work, and in that case Esc also does the game's usual thing. When the game shuts down, the plugin removes its own patches, and only its own.
- If drawing ever fails, the graph hides itself and the error goes to the game log instead of breaking the game.

## Building

This project uses the [client plugin template](https://github.com/CometWorks/client-plugin-template). Set `Bin64` and `Pulsar` in `Directory.Build.props.user`, then build it. The build deploys the plugin to Pulsar's `Local` folder. You can also add this folder in Pulsar as a Development Folder and let Pulsar compile it.

## Status

Tested in game on Windows with Pulsar's Interim runtime (game version 1.211.019). Not tested yet with Pulsar's Legacy runtime, on Linux or under Proton.
