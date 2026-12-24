HS2 Event Map Unlock 2.6.0 — DHH compatibility source

Contents:
- src/HS2.EventMapUnlock.cs
- HS2.EventMapUnlock.csproj
- .github/workflows/build.yml

This build targets .NET Framework 4.0, matching the framework attribute observed in DHH_AI4.dll.
It references BepInEx 5.4.23.2, Harmony and UnityEngine.CoreModule 2018.4.11.
It uses Start() as the observed lifecycle entry point in DHH_AI4.dll.

Important:
- Map IDs 50–53 are candidate IDs inherited from the recovered 2.0.0 implementation, not independently verified for every HS2 1.2.3 install.
- The plugin logs observed map IDs and patch results.
- The original event-start callback is not modified.
- This source has not yet been built or tested in the game.
- GitHub writes previously returned HTTP 403; these files have not been committed or built.

Replace the corresponding repository files with this package, preserving paths, then inspect Actions before installing the resulting DLL.
