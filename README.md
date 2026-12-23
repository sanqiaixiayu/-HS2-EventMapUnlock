# HS2 Event Map Unlock

A BepInEx 5 plugin for Honey Select 2. It targets the four built-in event-only maps in the normal lobby/date map selector:

| Map | MapInfo ID |
|---|---:|
| Shower | 52 |
| Bath | 53 |
| Western-style toilet | 50 |
| Japanese-style toilet | 51 |

The separately named Public Bath is not one of the four requested maps.

## What it patches

1. The compiler-generated predicate used by `HS2.LobbyMapSelectUI.InitList()`. The original predicate checks `Param.Draw != -1 && Param.Events.Contains(-1)`; the plugin bypasses that predicate only for IDs 50–53 listed above.
2. `HS2.LobbyMapSelectInfoScrollController.Init()`. After the game's scroll data is built, the plugin sets `isEnable = true` and `isLock = false` only on the four target map rows.

All other map entries retain the game's original filtering and lock state.

## Build and install

GitHub Actions builds the DLL automatically after a push. Open the repository's **Actions** tab, open the latest successful run, and download the `HS2-EventMapUnlock-DLL` artifact. Extract `HS2.EventMapUnlock.dll` into:

`HoneySelect2/BepInEx/plugins/`

Restart the game. Check `BepInEx/LogOutput.log` for the plugin's startup and row-count messages.

## Compatibility / verification

- Intended for Honey Select 2 with BepInEx 5.
- Uses runtime reflection and Harmony; it does not modify game data files.
- The filter method signature and `ScrollData` field names were cross-checked against the supplied assembly metadata and existing HS2 mod usage.
- The four map IDs were inferred from the supplied map-info bundle's serialized record order and ID markers. They have not yet been verified in a running game.
- This build still requires an in-game test. A visible, enabled row does not by itself prove that the game's scene loader accepts the map as a free-date start location. If selection still fails, the next patch point is the scene-start validation path.
