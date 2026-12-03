using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// In-game smoke tests, started with <c>-- --smoke-test</c> (see tools/qa.ps1).
/// Drives the real UI with mouse/keyboard events and plays maps, then quits with exit code 0 (all passed) or 1.
/// Tests restore every setting they touch and delete files they create.
/// <para>
/// Adding a feature? Add a test to <see cref="tests"/>. Generic tests (top bar menus, settings panels, modifiers)
/// already cover new menus, settings and modifiers automatically.
/// </para>
/// </summary>
public partial class SmokeTestRunner : Node
{
    public const string ARGUMENT = "--smoke-test";
    public const string OFFLINE_ARGUMENT = "--smoke-test-offline";

    private const string prefix = "[SMOKE]";

    private sealed class SkipException(string reason) : Exception(reason);

    private readonly List<(string Name, Func<Task> Run)> tests = [];
    private readonly List<string> failures = [];
    private int passed = 0;
    private int skipped = 0;
    private bool offline = false;
    private string recordedReplay = null;

    public static bool Requested() => OS.GetCmdlineUserArgs().Contains(ARGUMENT) || OS.GetCmdlineUserArgs().Contains(OFFLINE_ARGUMENT);

    public override void _Ready()
    {
        offline = OS.GetCmdlineUserArgs().Contains(OFFLINE_ARGUMENT);
        ProcessMode = ProcessModeEnum.Always;

        // Never make noise while testing; bus mute is not saved to settings
        AudioServer.SetBusMute(0, true);

        tests.Add(("Boot reaches the main menu", bootReachesMainMenu));
        tests.Add(("Every installed map points at its own folder", mapLibraryIntact));
        tests.Add(("Every top bar button opens its menu", topBarButtonsOpenMenus));
        tests.Add(("Every menu fills the screen", menusFillScreen));
        tests.Add(("Browse lists maps from rhythia.com", browseListsMaps));
        tests.Add(("Browse lists skin assets", browseListsSkins));
        tests.Add(("Map filters popup opens and filters the list", mapFilters));
        tests.Add(("Every visible setting has a settings panel", settingsPanelsExist));
        tests.Add(("Keybind box captures a key and Backspace resets it", keybindCapture));
        tests.Add(("Colorset editor saves and selects a colorset", colorsetEditor));
        tests.Add(("Every modifier has an icon, a replay name and a unique name", modifiersRegistered));
        tests.Add(("Sudden Death and No Fail exclude each other", suddenDeathExcludesNoFail));
        tests.Add(("Autoplay run: hits, pitch lock, offsets, playfield offset", autoplayRun));
        tests.Add(("Rebound pause key pauses the game", reboundPauseKey));
        tests.Add(("Sudden Death fails on the first miss", suddenDeathFails));
        tests.Add(("Replay analysis overlay shows during replays", replayOverlay));

        Callable
            .From(() =>
            {
                _ = runAll();
            })
            .CallDeferred();
    }

    private async Task runAll()
    {
        log($"Running {tests.Count} tests{(offline ? " (offline)" : "")}");

        foreach ((string name, Func<Task> run) in tests)
        {
            try
            {
                await run();
                passed++;
                log($"PASS  {name}");
            }
            catch (SkipException skip)
            {
                skipped++;
                log($"SKIP  {name}: {skip.Message}");
            }
            catch (Exception exception)
            {
                failures.Add(name);
                log($"FAIL  {name}: {exception.Message}");
                await recover();
            }
        }

        cleanup();

        log($"RESULT passed={passed} failed={failures.Count} skipped={skipped}");

        GetTree().Quit(failures.Count == 0 ? 0 : 1);
    }

    #region Tests

    private async Task bootReachesMainMenu()
    {
        await waitUntil(() => SceneManager.Scene is MainMenu menu && menu.IsInsideTree(), 90, "main menu never loaded");
        await waitUntil(() => MapManager.Maps.Count > 0 || frames > 120, 30, "maps never initialized");
        await seconds(1);
    }

    private async Task mapLibraryIntact()
    {
        List<string> broken =
        [
            .. MapManager.Maps.Where(map => !map.Ephemeral && !Directory.Exists($"{MapUtil.MapsFolder}/{map.Name}")).Select(map => map.Name),
        ];

        check(broken.Count == 0, $"{broken.Count} maps have no folder named after them, e.g. '{broken.FirstOrDefault()}'");
        check(Map.NameFromPath("maps/artist feat. someone - song") == "artist feat. someone - song", "folder names with dots are cut");
        check(Map.NameFromPath("C:/x/some.map.sspm") == "some.map", "map file extension not stripped");

        await frame();
    }

    private async Task topBarButtonsOpenMenus()
    {
        MainMenu menu = mainMenu();
        var buttons = menu.TopBar.GetNode("MenuButtons").GetChildren().OfType<Button>().ToList();

        check(buttons.Count >= 3, "expected top bar buttons");

        foreach (Button button in buttons.Where(button => button.Name != "Home").Append(buttons.First(button => button.Name == "Home")))
        {
            await click(button);
            await seconds(0.4);

            check(menu.CurrentMenu?.Name == button.Name, $"clicking '{button.Name}' showed '{menu.CurrentMenu?.Name}'");
            check(menu.CurrentMenu.Visible && menu.CurrentMenu.Modulate.A > 0.9f, $"menu '{button.Name}' is not visible after clicking");
        }
    }

    private async Task menusFillScreen()
    {
        MainMenu menu = mainMenu();
        Vector2 screen = menu.GetViewport().GetVisibleRect().Size;

        foreach (Panel panel in menu.GetNode("Menus").GetChildren().OfType<Panel>())
        {
            await openMenu(panel.Name);

            Vector2 size = panel.GetGlobalRect().Size;
            check(size.X >= screen.X * 0.95f && size.Y >= screen.Y * 0.95f, $"menu '{panel.Name}' is {size}, screen is {screen}");
        }

        await openMenu("Home");
    }

    private async Task browseListsMaps()
    {
        requireOnline();

        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Maps"));

        ScrollContainer scroll = descendants<ScrollContainer>(browse).First();
        check(scroll.Size.Y > 200, $"results area is only {scroll.Size.Y}px tall");

        VBoxContainer results = (VBoxContainer)scroll.GetChild(0);
        await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Any(), 30, "no map rows appeared");

        PanelContainer row = results.GetChildren().OfType<PanelContainer>().First();
        check(row.GetGlobalRect().Size.Y > 40, "map row has no height");
        check(descendants<Button>(row).Any(button => button.Text == "Download" && !button.Disabled), "map row has no enabled Download button");
        check(rectVisible(row), "first map row is not on screen");

        Label pageInfo = descendants<Label>(browse).First(label => label.Text.StartsWith("Page ", StringComparison.Ordinal));
        check(pageInfo.IsVisibleInTree() && rectVisible(pageInfo), "page counter is not visible");

        // Next page loads another page
        await click(findButton(browse, "Next >"));
        await waitUntil(() => pageInfo.Text.StartsWith("Page 2", StringComparison.Ordinal), 30, "next page did not load");
        await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Any(), 30, "page 2 has no rows");
    }

    private async Task browseListsSkins()
    {
        requireOnline();

        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Skins"));

        VBoxContainer results = (VBoxContainer)descendants<ScrollContainer>(browse).First().GetChild(0);
        await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Any(), 30, "no colorset rows appeared");
        check(descendants<Button>(results).Any(button => button.Text is "Install" or "Installed"), "skin rows have no Install button");

        OptionButton type = descendants<OptionButton>(browse).First(option => option.IsVisibleInTree() && option.GetItemText(0) == "Colorsets");

        for (int i = 1; i < type.ItemCount; i++)
        {
            type.Select(i);
            type.EmitSignal(OptionButton.SignalName.ItemSelected, i);
            await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Any(), 30, $"no rows for {type.GetItemText(i)}");
        }

        type.Select(0);
        type.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
        await click(findButton(browse, "Maps"));
        await openMenu("Home");
    }

    private async Task mapFilters()
    {
        if (MapManager.Maps.Count == 0)
        {
            throw new SkipException("no maps installed");
        }

        Panel play = await openMenu("Play");
        Button filters = play.GetNode<Button>("SubTopBar/HBoxContainer/Filters");

        check(!filters.Disabled, "Filters button is disabled");

        await click(filters);
        Control popup = descendants<PanelContainer>(filters).First();
        check(popup.Visible && popup.Size.Y > 100, "filter popup did not open");
        check(rectVisible(popup), "filter popup is off screen");

        MapList list = MapList.Instance;
        int all = list.Maps.Count;

        // Every difficulty toggle narrows the list to that difficulty
        foreach (int difficulty in MapManager.Maps.Select(map => map.Difficulty).Distinct())
        {
            MapFilters.Reset();
            MapFilters.Difficulties.Add(difficulty);
            MapFilters.NotifyChanged();

            check(list.Maps.Count > 0 && list.Maps.All(map => map.Difficulty == difficulty), $"difficulty {difficulty} filter is wrong");
        }

        MapFilters.Reset();
        MapFilters.MinLength = 60;
        MapFilters.NotifyChanged();
        check(list.Maps.All(map => map.Length >= 60000), "min length filter lets short maps through");

        MapFilters.Reset();
        MapFilters.Played = MapFilters.PlayedFilter.Unplayed;
        MapFilters.NotifyChanged();
        check(list.Maps.All(map => map.PlayCount == 0), "unplayed filter shows played maps");

        MapFilters.Reset();
        check(list.Maps.Count == all, $"reset shows {list.Maps.Count} maps, expected {all}");

        // Clicking outside closes the popup
        await clickAt(new Vector2(5, play.GetViewportRect().Size.Y - 5));
        check(!popup.Visible, "filter popup did not close on outside click");

        await openMenu("Home");
    }

    private async Task settingsPanelsExist()
    {
        SettingsMenu menu = SettingsMenu.Instance;
        check(menu != null, "settings menu missing");

        foreach ((SettingsSection section, List<ISettingsItem> items) in SettingsManager.Instance.Settings.ToOrderedSectionList())
        {
            if (section == SettingsSection.None)
            {
                continue;
            }

            check(menu.FindChildren(section.ToString(), "ScrollContainer", true, false).Count > 0, $"settings section {section} has no category");

            foreach (ISettingsItem item in items.Where(item => item.Visible))
            {
                check(menu.FindChild(item.Id, true, false) != null, $"setting {item.Id} has no panel");
            }
        }

        await frame();
    }

    private async Task keybindCapture()
    {
        var settings = SettingsManager.Instance.Settings;
        string original = settings.KeyPause.Value;

        try
        {
            SettingsMenu menu = SettingsMenu.Instance;
            menu.ShowMenu(true);
            await seconds(0.4);
            menu.SelectCategory((ScrollContainer)menu.FindChildren("Keybinds", "ScrollContainer", true, false)[0]);
            await seconds(0.2);

            LineEdit box = descendants<LineEdit>((Control)menu.FindChild("KeyPause", true, false)).First(edit => edit.IsVisibleInTree());

            await click(box);
            check(box.HasFocus(), "keybind box did not take focus on click");

            await pressKey(Key.K);
            check(settings.KeyPause.Value == "K", $"pressing K stored '{settings.KeyPause.Value}'");
            check(box.Text == "K", $"box shows '{box.Text}'");

            await click(box);
            await pressKey(Key.Backspace);
            check(settings.KeyPause.Value == "Escape", $"Backspace stored '{settings.KeyPause.Value}'");

            check(SettingsProfile.ParseKey("QuoteLeft", Key.None) == Key.Quoteleft, "ParseKey QuoteLeft");
            check(SettingsProfile.ParseKey("nonsense key", Key.F) == Key.F, "ParseKey fallback");
        }
        finally
        {
            settings.KeyPause.Value = original;
            SettingsMenu.Instance.HideMenu();
            await seconds(0.3);
        }
    }

    private async Task colorsetEditor()
    {
        const string name = "__smoke_test_colorset__";
        var settings = SettingsManager.Instance.Settings;
        string original = settings.NoteColors.Value;
        string path = $"{Constants.USER_FOLDER}/colorsets/{name}.txt";

        try
        {
            ColorsetEditor.Open();
            await seconds(0.3);

            ColorsetEditor editor = GetTree().Root.GetChildren().OfType<ColorsetEditor>().FirstOrDefault();
            check(editor != null && editor.Visible, "colorset editor did not open");
            check(descendants<ColorPickerButton>(editor).Any(), "editor shows no colors");

            descendants<LineEdit>(editor).First().Text = name;
            descendants<Button>(editor).First(button => button.Text == "Save & Use").EmitSignal(BaseButton.SignalName.Pressed);
            await seconds(0.3);

            check(File.Exists(path), "colorset file was not written");
            check(settings.NoteColors.Value == name, "colorset was not selected");
            check(File.ReadAllText(path).Split(',').All(entry => Color.HtmlIsValid(entry)), "colorset file has invalid colors");
        }
        finally
        {
            settings.NoteColors.List.Values.Remove(name);
            settings.NoteColors.Value = original;

            if (File.Exists(path))
            {
                File.Delete(path);
            }

            SettingsMenu.Instance?.RefreshList(settings.NoteColors);
        }
    }

    private async Task modifiersRegistered()
    {
        check(Rhythia.Modifiers.Length > 0, "no modifiers registered");
        check(Rhythia.Modifiers.Select(mod => mod.Name).Distinct().Count() == Rhythia.Modifiers.Length, "duplicate modifier names");

        foreach (Modifier mod in Rhythia.Modifiers)
        {
            check(util.Misc.GetModIcon(mod.Name) != null, $"{mod.Name} has no icon");

            foreach (Type other in mod.IncompatibleMods)
            {
                check(Rhythia.Modifiers.Any(m => m.GetType() == other), $"{mod.Name} lists unregistered incompatible {other.Name}");
            }
        }

        // Replays store modifiers by name and must load every registered one back
        foreach (Modifier mod in Rhythia.Modifiers)
        {
            check(Replay.CreateModifier(mod.Name)?.GetType() == mod.GetType(), $"replays cannot load modifier {mod.Name}");
        }

        await frame();
    }

    private async Task suddenDeathExcludesNoFail()
    {
        List<Modifier> original = [.. Lobby.Modifiers];

        try
        {
            Modifier noFail = Rhythia.Modifiers.First(mod => mod is NoFailModifier);
            Modifier suddenDeath = Rhythia.Modifiers.First(mod => mod is SuddenDeathModifier);

            Lobby.Modifiers.Clear();
            Lobby.SetModifier(noFail, true);
            Lobby.SetModifier(suddenDeath, true);
            check(Lobby.Modifiers.Contains(suddenDeath) && !Lobby.Modifiers.Contains(noFail), "enabling Sudden Death kept No Fail");

            Lobby.SetModifier(noFail, true);
            check(Lobby.Modifiers.Contains(noFail) && !Lobby.Modifiers.Contains(suddenDeath), "enabling No Fail kept Sudden Death");
        }
        finally
        {
            Lobby.Modifiers.Clear();
            Lobby.Modifiers.AddRange(original);
        }

        await frame();
    }

    private async Task autoplayRun()
    {
        Map map = pickMap();
        var settings = SettingsManager.Instance.Settings;
        bool pitchLock = settings.PitchLock.Value;
        double offsetX = settings.PlayfieldOffsetX.Value;

        try
        {
            settings.PitchLock.Value = true;
            settings.PlayfieldOffsetX.Value = 1;

            await play(map, 1.5, [new AutoplayModifier()]);

            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 0, 30, "autoplay hit nothing");

            check(Game.Attempt.Misses == 0, $"autoplay missed {Game.Attempt.Misses} notes");
            check(Mathf.IsEqualApprox(runner.Camera.HOffset, -1f), $"playfield offset not applied (HOffset {runner.Camera.HOffset})");
            check(Game.Attempt.AudioOffset == settings.LocalOffset.Value + Game.Attempt.Map.LocalOffset, "audio offset ignores per-map offset");

            int bus = AudioServer.GetBusIndex("Song");
            check(bus >= 0, "Song audio bus missing");
            check(AudioServer.IsBusEffectEnabled(bus, 0), "pitch lock effect not enabled at 1.5x");
            float scale = ((AudioEffectPitchShift)AudioServer.GetBusEffect(bus, 0)).PitchScale;
            check(Mathf.Abs(scale - 1 / 1.5f) < 0.01f, $"pitch lock scale {scale}");

            check(descendants<ReplayAnalysisOverlay>(Game.Instance).All(overlay => !overlay.Visible), "replay overlay visible outside replays");
        }
        finally
        {
            settings.PitchLock.Value = pitchLock;
            settings.PlayfieldOffsetX.Value = offsetX;
            await leaveGame();
        }
    }

    private async Task reboundPauseKey()
    {
        var settings = SettingsManager.Instance.Settings;
        string original = settings.KeyPause.Value;

        try
        {
            settings.KeyPause.Value = "K";

            await play(pickMap(), 1, [new AutoplayModifier()]);

            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Progress > 500, 30, "game did not start");

            await pressKey(Key.Escape);
            await seconds(0.2);
            check(runner.Playing, "old pause key (Escape) still pauses");

            await pressKey(Key.K);
            await seconds(0.2);
            check(!runner.Playing, "rebound pause key K did not pause");
        }
        finally
        {
            settings.KeyPause.Value = original;
            await leaveGame();
        }
    }

    private async Task suddenDeathFails()
    {
        var settings = SettingsManager.Instance.Settings;
        bool autoRestart = settings.AutoRestartOnDeath.Value;
        bool record = settings.RecordReplays.Value;

        try
        {
            settings.AutoRestartOnDeath.Value = false;
            settings.RecordReplays.Value = true;

            await play(pickMap(), 1, [new SuddenDeathModifier()]);

            await waitUntil(() => Game.Attempt.Misses > 0, 30, "no note was missed");
            await waitUntil(() => !Game.Attempt.Alive, 5, "first miss did not fail the run");

            check(Game.Attempt.Misses == 1, $"run continued for {Game.Attempt.Misses} misses");

            await waitUntil(() => Game.Attempt.Stopped, 10, "failed run never stopped");
            await waitUntil(() => !string.IsNullOrEmpty(Game.Attempt.ReplayPath) && File.Exists(Game.Attempt.ReplayPath), 10, "no replay saved");

            recordedReplay = Game.Attempt.ReplayPath;
        }
        finally
        {
            settings.AutoRestartOnDeath.Value = autoRestart;
            settings.RecordReplays.Value = record;
            await leaveGame();
        }
    }

    private async Task replayOverlay()
    {
        if (recordedReplay == null)
        {
            throw new SkipException("no replay recorded by the Sudden Death test");
        }

        Replay replay = new(recordedReplay);
        check(replay.Valid, "recorded replay is invalid");

        try
        {
            Game.StartQueued = false;
            Game.Play(MapParser.Decode(replay.MapFilePath), replay.Speed, replay.StartFrom, replay.CameraMode, replay.Modifiers, null, [replay]);
            await waitUntil(() => SceneManager.Scene is Game game && game.IsInsideTree() && game.Runner.Playing, 30, "replay did not start");
            await seconds(1);

            ReplayAnalysisOverlay overlay = descendants<ReplayAnalysisOverlay>(Game.Instance).FirstOrDefault();
            check(overlay != null, "overlay missing");
            check(overlay.Visible, "overlay hidden during replay");

            Vector2 screen = overlay.GetViewportRect().Size;
            check(overlay.Size.X >= screen.X * 0.95f && overlay.Size.Y >= screen.Y * 0.95f, $"overlay is {overlay.Size}, screen is {screen}");

            Label info = descendants<Label>(overlay).First();
            check(info.Text.Contains("Replay analysis", StringComparison.Ordinal) && rectVisible(info), "overlay stats not shown");

            await pressKey(Key.H);
            await frame();
            check(!overlay.Visible, "H did not hide the overlay");
            await pressKey(Key.H);
        }
        finally
        {
            await leaveGame();
        }
    }

    #endregion

    #region Game helpers

    private static Map pickMap()
    {
        Map map = MapManager
            .Maps.Where(map => map.Length > 15000 && !map.Ephemeral)
            .OrderBy(map => map.Length)
            .FirstOrDefault(map => map.Notes.Length > 20);

        return map ?? throw new SkipException("no playable map installed");
    }

    private async Task play(Map map, double speed, List<Modifier> mods)
    {
        Note[] notes = map.Notes;

        // Start just before the first note; a non-zero start also keeps test runs off the local leaderboard
        double startFrom = Math.Max(1, notes[0].Millisecond - 1500);

        Game.StartQueued = false;
        Game.Play(map, speed, startFrom, new CameraLock(), mods);

        await waitUntil(() => SceneManager.Scene is Game game && game.IsInsideTree() && game.Runner != null, 30, "game scene did not load");
    }

    private async Task leaveGame()
    {
        if (Game.Instance?.Runner?.Attempt is Attempt attempt && !attempt.Stopped)
        {
            Game.Instance.Runner.Stop(false);
        }

        Game.StartQueued = false;

        if (SceneManager.Scene is not MainMenu)
        {
            SceneManager.Load("res://scenes/main_menu.tscn", true);
            await waitUntil(() => SceneManager.Scene is MainMenu menu && menu.IsInsideTree(), 30, "could not return to main menu");
        }

        Input.MouseMode = Input.MouseModeEnum.Visible;
        await seconds(0.5);
    }

    private async Task recover()
    {
        try
        {
            MapFilters.Reset();
            SettingsMenu.Instance?.HideMenu();
            await leaveGame();
            await openMenu("Home");
        }
        catch (Exception exception)
        {
            log($"      (recovery failed: {exception.Message})");
        }
    }

    private void cleanup()
    {
        if (recordedReplay != null && File.Exists(recordedReplay))
        {
            File.Delete(recordedReplay);
        }
    }

    #endregion

    #region UI helpers

    private static MainMenu mainMenu() => SceneManager.Scene as MainMenu ?? throw new InvalidOperationException("not on the main menu");

    private async Task<Panel> openMenu(string name)
    {
        MainMenu menu = mainMenu();
        Button button = menu.TopBar.GetNode<Button>($"MenuButtons/{name}");

        if (menu.CurrentMenu?.Name != name)
        {
            await click(button);
            await seconds(0.4);
        }

        check(menu.CurrentMenu?.Name == name, $"could not open menu {name}");

        return menu.CurrentMenu;
    }

    private static Button findButton(Node root, string text) =>
        descendants<Button>(root).FirstOrDefault(button => button.Text == text && button.IsVisibleInTree())
        ?? throw new InvalidOperationException($"no visible button '{text}'");

    private static IEnumerable<T> descendants<T>(Node root)
        where T : Node
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is T match)
            {
                yield return match;
            }

            foreach (T nested in descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static string describe(Control control) =>
        control is Button button && button.Text != ""
            ? $"{button.Text}` button, rect {control.GetGlobalRect()}"
            : $"{control.Name}, rect {control.GetGlobalRect()}";

    private bool rectVisible(Control control)
    {
        Rect2 screen = control.GetViewportRect();
        Rect2 rect = control.GetGlobalRect();

        return control.IsVisibleInTree() && rect.Size.X > 0 && rect.Size.Y > 0 && screen.Intersects(rect);
    }

    /// <summary>
    /// Clicks the centre of a control with real mouse events, failing if another control would receive the click
    /// </summary>
    private async Task click(Control control)
    {
        check(control.IsVisibleInTree(), $"'{control.Name}' is not visible");

        Vector2 position = control.GetGlobalTransformWithCanvas() * (control.Size / 2);

        await moveMouse(position);

        Control hovered = GetViewport().GuiGetHoveredControl();
        check(
            hovered == control || (hovered != null && control.IsAncestorOf(hovered)),
            $"click on '{describe(control)}' at {position} (screen {control.GetViewportRect().Size}) would hit '{hovered?.GetPath()}' instead"
        );

        await clickAt(position);
    }

    private async Task moveMouse(Vector2 position)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position }, true);
        await frame();
        await frame();
    }

    private async Task clickAt(Vector2 position)
    {
        await moveMouse(position);

        foreach (bool pressed in new[] { true, false })
        {
            var mouseEvent = new InputEventMouseButton
            {
                Position = position,
                GlobalPosition = position,
                ButtonIndex = MouseButton.Left,
                ButtonMask = pressed ? MouseButtonMask.Left : 0,
                Pressed = pressed,
            };

            GetViewport().PushInput(mouseEvent, true);
            await frame();
        }

        await frame();
    }

    private async Task pressKey(Key key)
    {
        foreach (bool pressed in new[] { true, false })
        {
            var keyEvent = new InputEventKey
            {
                Keycode = key,
                PhysicalKeycode = key,
                Pressed = pressed,
            };

            Input.ParseInputEvent(keyEvent);
            await frame();
        }

        await frame();
    }

    #endregion

    #region Waiting and assertions

    private int frames = 0;

    public override void _Process(double delta) => frames++;

    private async Task frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task seconds(double time) => await ToSignal(GetTree().CreateTimer(time, true, false, true), SceneTreeTimer.SignalName.Timeout);

    private async Task waitUntil(Func<bool> condition, double timeout, string message)
    {
        ulong deadline = Time.GetTicksMsec() + (ulong)(timeout * 1000);

        while (!condition())
        {
            if (Time.GetTicksMsec() > deadline)
            {
                throw new TimeoutException($"{message} (after {timeout}s)");
            }

            await frame();
        }
    }

    private void requireOnline()
    {
        if (offline)
        {
            throw new SkipException("offline run");
        }
    }

    private static void check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void log(string message) => GD.Print($"{prefix} {message}");

    #endregion
}
