# Quality check

Run before committing or after adding a feature:

```powershell
./tools/qa.ps1            # build, formatting, in-game smoke tests (~2 min)
./tools/qa.ps1 -Offline   # skip tests that need rhythia.com
./tools/qa.ps1 -SkipTests # build + formatting only (same as CI)
```

The smoke tests start the real game (`Godot --path . -- --smoke-test`) and drive it with mouse and keyboard
events: they open every top bar menu, click buttons, rebind keys, save a colorset, browse rhythia.com, and play maps
with Autoplay and Sudden Death, including a replay. Any failed check or engine error (`ERROR:`, exceptions) fails the run.

Tests use your normal user folder, but restore every setting they change and delete the files they create
(test colorset, recorded replay). Runs start after the first note so they never touch the local leaderboard.

## UI screenshots

To review the UI, save a screenshot of every menu, popup, settings page and the game:

```powershell
& "<Godot console exe>" --path . -- --ui-screenshots            # saves to %TEMP%\rhythia-ui
& "<Godot console exe>" --path . -- --ui-screenshots=C:\shots   # or a folder of your choice
```

## Adding tests

Tests live in `scripts/tests/SmokeTestRunner.cs`. Add a method and register it in `_Ready`:

```csharp
tests.Add(("My feature does X", myFeature));
```

Use `click(control)` for real clicks (it fails if something covers the control), `pressKey(Key.X)`,
`waitUntil(condition, seconds, message)`, `check(condition, message)` and `play(map, speed, mods)`.
Throw `SkipException` when a test cannot run (e.g. no maps installed).

These generic tests already cover new work automatically:

- every top bar button opens its menu, and every menu fills the screen
- every visible setting gets a panel in the settings menu
- every registered modifier has an icon, a unique name and loads back from replays
- every installed map points at its own folder
