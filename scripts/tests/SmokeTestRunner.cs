using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
    public const string SCREENSHOT_ARGUMENT = "--ui-screenshots";
    public const string RECORD_ARGUMENT = "--record-gameplay";
    public const string TOUR_ARGUMENT = "--record-tour";

    /// <summary>
    /// Limits --ui-screenshots to these top bar menus and skips the popups, settings and gameplay shots,
    /// for example --shots-only=Play or --shots-only=Play|Browse
    /// </summary>
    public const string SHOTS_ONLY_ARGUMENT = "--shots-only=";

    /// <summary>
    /// Runs only the tests whose name contains the text after this argument, for example --smoke-only=Browse|Settings
    /// </summary>
    public const string ONLY_ARGUMENT = "--smoke-only=";

    private const string prefix = "[SMOKE]";

    private sealed class SkipException(string reason) : Exception(reason);

    private readonly List<(string Name, Func<Task> Run)> tests = [];
    private readonly List<string> failures = [];
    private int passed = 0;
    private int skipped = 0;
    private bool offline = false;
    private string recordedReplay = null;

    public static bool Requested() =>
        OS.GetCmdlineUserArgs()
            .Any(argument =>
                argument is ARGUMENT or OFFLINE_ARGUMENT
                || argument.StartsWith(SCREENSHOT_ARGUMENT, StringComparison.Ordinal)
                || argument.StartsWith(RECORD_ARGUMENT, StringComparison.Ordinal)
                || argument.StartsWith(TOUR_ARGUMENT, StringComparison.Ordinal)
            );

    public override void _Ready()
    {
        offline = OS.GetCmdlineUserArgs().Contains(OFFLINE_ARGUMENT);
        ProcessMode = ProcessModeEnum.Always;

        // Never make noise while testing, but keep the sound in recordings; bus mute is not saved to settings
        bool recording = OS.GetCmdlineUserArgs()
            .Any(argument =>
                argument.StartsWith(RECORD_ARGUMENT, StringComparison.Ordinal) || argument.StartsWith(TOUR_ARGUMENT, StringComparison.Ordinal)
            );
        AudioServer.SetBusMute(0, !recording);

        tests.Add(("Boot reaches the main menu", bootReachesMainMenu));
        tests.Add(("Every installed map points at its own folder", mapLibraryIntact));
        tests.Add(("Every top bar button opens its menu", topBarButtonsOpenMenus));
        tests.Add(("Every menu fills the screen", menusFillScreen));
        tests.Add(("The UI grows with windows above 1080p", uiScale));
        tests.Add(("Browse lists maps from rhythia.com", browseListsMaps));
        tests.Add(("Browse downloads a map and its toast opens it in Play", browseDownloadOpensInPlay));
        tests.Add(("Browse tells maps with the same title and mapper apart", browseMatchesLibrary));
        tests.Add(("Browse combines the lists of two servers", browseCombinesFeeds));
        tests.Add(("Browse lists maps from both sources together", browseBothSources));
        tests.Add(("Browse lists, downloads and deletes Community maps", browseCommunityMaps));
        tests.Add(("Browse lists skin assets", browseListsSkins));
        tests.Add(("Browse filters maps by difficulty", browseDifficultyFilter));
        tests.Add(("Installing a skin pack from Browse selects it in settings", browseInstallsSkinPack));
        tests.Add(("Menus keep working after playing a map (later tests check filters and the now-playing card)", menusAfterPlaying));
        // After a map was played, so the cached game scene has to pick up the new skin
        tests.Add(("Steam skin packs (.rhs) install as a skin with a note image", rhsSkinInstall));
        tests.Add(("Steam skin packs with a 3D note model, a hit sound and a grid use them, also in the settings preview", rhsNoteModel));
        tests.Add(("Files without a playable video are turned away, and a video is stopped before its folder is replaced", videoFiles));
        tests.Add(("A skin's background video plays in game (set RHYTHIA_TEST_VIDEO to try another file)", backgroundVideoPlays));
        tests.Add(("A map's own video follows the song: start, pause, seeking, speed and the off switches", mapVideo));
        tests.Add(("An installed skin plays and is captured (set RHYTHIA_TEST_SKIN to its name)", installedSkinScreenshot));
        tests.Add(("Skin packs install, play and are captured (set RHYTHIA_TEST_PACKS to .rhs files split by ;)", skinPackScreenshots));
        tests.Add(
            (
                "Installed skins show in the settings preview, video included (set RHYTHIA_TEST_PREVIEW_SKINS to names split by ;)",
                previewSkinScreenshots
            )
        );
        tests.Add(("Map filters popup opens and filters the list", mapFilters));
        tests.Add(("Sorting by Date Added lists the newest maps first", sortByDateAdded));
        tests.Add(("Clicking a toast runs its action", clickableToast));
        tests.Add(("A map without a usable name can't take over the maps folder", mapFolderNames));
        tests.Add(("A .rhm map imports with and without a cover", rhmCovers));
        tests.Add(("A broken .phxm leaves the installed map alone", brokenMapKeepsInstalled));
        tests.Add(("Importing from Rhythia keeps the files it replaces", importBackup));
        tests.Add(("A new profile can't take an existing name", profileNameTaken));
        tests.Add(("Saving leaves a skin's config as its author wrote it", skinConfigKept));
        tests.Add(("A run ends on the results screen even if its score can't be saved", scoreSaveFails));
        tests.Add(("One broken map doesn't stop the library from loading, and uppercase map files are read", librarySync));
        tests.Add(("Maps moved into other folders keep their favorite, offset, files and replays", mapsMoved));
        tests.Add(("The start time box reads minutes and seconds", startTimeInput));
        tests.Add(("Results: rebound keys retry and leave, and Escape first closes the settings", resultsKeys));
        tests.Add(("The user folder only changes once the game restarts", userFolderCancel));
        tests.Add(("Deleting the selected map in Browse stays in Browse", deleteFromBrowse));
        tests.Add(("Changing the skin works after the map list was a grid", skinChangeAfterGrid));
        tests.Add(("A toast can start with a very long word", longToast));
        tests.Add(("Cover links with spaces are escaped for Discord", coverLinks));
        tests.Add(("Wav songs load like Godot loads them", wavSongs));
        tests.Add(("In a song, keys typed into menus and finished imports are left alone", keysWhileTyping));
        tests.Add(("Scrolling the map offset in a song saves it without rebuilding the map list", mapOffsetSaved));
        tests.Add(("The settings preview stops when the settings close", previewStops));
        tests.Add(("Reloading the library keeps the maps the menus show", libraryReload));
        tests.Add(("Restarting right as a song ends stays in the game", restartAtTheEnd));
        tests.Add(("A new song shows its cover on Home, but not on other tabs", nowPlayingPopup));
        tests.Add(("Hovering the song title on Home slides its cover up", jukeboxHoverCover));
        tests.Add(("Modifiers are stacked in columns of three", modifierColumns));
        tests.Add(("Extras credits Rhythia Plus and links point at its repo", extrasLinks));
        tests.Add(("Live preview follows note, camera and cursor settings", livePreview));
        tests.Add(("Live preview plays the HUD: popups, health, counters and toggles", hudPreview));
        tests.Add(("Custom hit sound can be set from a file and reset", customHitSound));
        tests.Add(("Discord shows Rhythia Plus, the map cover and a download button", discordPresence));
        tests.Add(("Every visible setting has a settings panel", settingsPanelsExist));
        tests.Add(("Settings search filters settings across categories", settingsSearch));
        tests.Add(("Right-clicking a setting title resets it", settingsRightClickReset));
        tests.Add(("Ctrl+number and Ctrl+Tab switch top bar menus", menuShortcuts));
        tests.Add(("Stats panel shows playtime, total score and favourite map", statsPanel));
        tests.Add(("Keybind box captures a key and Backspace resets it", keybindCapture));
        tests.Add(("Colorset editor saves and selects a colorset", colorsetEditor));
        tests.Add(("Import popup reads pasted Discord links and installs .zip map packs", importLinksAndPacks));
        tests.Add(("Every modifier has an icon, a replay name and a unique name", modifiersRegistered));
        tests.Add(("Sudden Death and No Fail exclude each other", suddenDeathExcludesNoFail));
        tests.Add(("Autoplay run: hits, pitch lock, offsets, playfield offset", autoplayRun));
        tests.Add(("A perfect run is worth 1,000,000 and late hits, misses and grades follow the score rules", scoreRules));
        tests.Add(("Scores from before the new scoring are converted once and none is lost", scoreConversion));
        tests.Add(("A perfect run ends with the full score and an S+ on the results", perfectResults));
        tests.Add(("Rebound pause key pauses the game", reboundPauseKey));
        tests.Add(("Sudden Death fails on the first miss", suddenDeathFails));
        tests.Add(("Replay analysis overlay shows during replays", replayOverlay));
        addExtraTests();
        addReplayTests();

        string screenshots = OS.GetCmdlineUserArgs().FirstOrDefault(argument => argument.StartsWith(SCREENSHOT_ARGUMENT, StringComparison.Ordinal));

        Callable
            .From(() =>
            {
                string record = OS.GetCmdlineUserArgs().FirstOrDefault(argument => argument.StartsWith(RECORD_ARGUMENT, StringComparison.Ordinal));

                string tour = OS.GetCmdlineUserArgs().FirstOrDefault(argument => argument.StartsWith(TOUR_ARGUMENT, StringComparison.Ordinal));

                _ =
                    tour != null ? recordTour(tour)
                    : record != null ? recordGameplay(record)
                    : screenshots != null ? captureScreenshots(screenshots)
                    : runAll();
            })
            .CallDeferred();
    }

    private async Task runAll()
    {
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(argument => argument.StartsWith(ONLY_ARGUMENT, StringComparison.Ordinal));

        if (only != null)
        {
            string[] filters = only[ONLY_ARGUMENT.Length..].Split('|', StringSplitOptions.RemoveEmptyEntries);
            tests.RemoveAll(test =>
                test.Name != "Boot reaches the main menu" && !filters.Any(filter => test.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            );
        }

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

    #region Screenshots

    /// <summary>
    /// Saves a screenshot of every menu, popup, settings page and the game for UI review.
    /// Started with <c>-- --ui-screenshots[=folder]</c>; defaults to %TEMP%/rhythia-ui.
    /// </summary>
    private async Task captureScreenshots(string argument)
    {
        int separator = argument.IndexOf('=', StringComparison.Ordinal);
        string folder = separator > 0 ? argument[(separator + 1)..] : Path.Combine(Path.GetTempPath(), "rhythia-ui");
        Directory.CreateDirectory(folder);

        int count = 0;
        string[] onlyMenus = OS.GetCmdlineUserArgs()
            .FirstOrDefault(each => each.StartsWith(SHOTS_ONLY_ARGUMENT, StringComparison.Ordinal))
            ?[SHOTS_ONLY_ARGUMENT.Length..].Split('|', StringSplitOptions.RemoveEmptyEntries);

        async Task shot(string name)
        {
            await seconds(0.6);
            Image image = GetViewport().GetTexture().GetImage();
            image.SavePng(Path.Combine(folder, $"{++count:00}-{name}.png"));
            log($"SHOT  {name}");
        }

        try
        {
            await bootReachesMainMenu();
            MainMenu menu = mainMenu();

            foreach (Button button in menu.TopBar.GetNode("MenuButtons").GetChildren().OfType<Button>())
            {
                if (onlyMenus != null && !onlyMenus.Contains(button.Name.ToString(), StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                Panel panel = await openMenu(button.Name);

                if (button.Name == "Browse")
                {
                    Container results = (Container)descendants<ScrollContainer>(panel).First().GetChild(0);
                    await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Any(), 30, "no browse rows");
                    await shot("browse-maps");
                    await click(results.GetChildren().OfType<PanelContainer>().First());
                    await waitUntil(() => SoundManager.PreviewPlaying, 60, "preview did not play");
                    await shot("browse-map-details");
                    await click(descendants<Button>(panel).First(source => source.Name == "CommunitySource"));
                    await waitUntil(() => results.GetChildren().OfType<MapCard>().Any(card => !card.IsQueuedForDeletion()), 30, "no maps of both");
                    await seconds(2);
                    await click(results.GetChildren().OfType<MapCard>().First(card => !card.IsQueuedForDeletion()));
                    await seconds(2);
                    await shot("browse-both");
                    await click(descendants<Button>(panel).First(source => source.Name == "RhythiaSource"));
                    await waitUntil(() => results.GetChildren().OfType<MapCard>().Any(card => !card.IsQueuedForDeletion()), 30, "no Community maps");
                    await seconds(2);
                    await shot("browse-community");
                    await click(descendants<Button>(panel).First(source => source.Name == "RhythiaSource"));
                    await click(descendants<Button>(panel).First(source => source.Name == "CommunitySource"));
                    await click(findButton(panel, "Skins"));
                    await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Any(), 30, "no skin rows");
                    await shot("browse-skins");
                    await click(findButton(panel, "Maps"));
                    continue;
                }

                await shot($"menu-{button.Name.ToString().ToLowerInvariant()}");
            }

            if (onlyMenus != null)
            {
                return;
            }

            Panel playMenu = await openMenu("Play");
            Button filters = playMenu.GetNode<Button>("SubTopBar/HBoxContainer/Filters");
            await click(filters);
            await shot("play-filters");
            await clickAt(new Vector2(5, playMenu.GetViewportRect().Size.Y - 5));

            Button sort = playMenu.GetNode<Button>("SubTopBar/HBoxContainer/Sort");
            await click(sort);
            await shot("play-sort");
            sort.ButtonPressed = false;

            MapList.Instance.Select(pickMap(), false);
            await seconds(0.8);
            await shot("play-map");
            await captureMapMenus(shot);

            if (RhythiaImport.SourceFolder != null)
            {
                OptionPopup import = RhythiaImport.Offer();
                await shot("import-rhythia");
                import.Hide();
                await waitUntil(() => !IsInstanceValid(import) || !import.IsVisibleInTree(), 5, "import popup did not close");
                await seconds(0.5);
            }

            await openMenu("Home");

            Map coverMap = MapManager.Maps.FirstOrDefault(map => map.Cover != Map.DefaultCover);

            if (coverMap != null)
            {
                SoundManager.PlayJukebox(coverMap, false);
                _ = ToastNotification.Notify("Downloaded a map, click to open it in Play", 0, true, true, () => { });
                await seconds(1.2);
                await shot("now-playing");
                await waitUntil(() => NowPlayingPopup.Instance == null || !NowPlayingPopup.Instance.Visible, 10, "now playing card stayed");

                Button songTitle = mainMenu().Jukebox.GetNode<Button>("Title/GoTo");
                songTitle.EmitSignal(Control.SignalName.MouseEntered);
                await seconds(0.5);
                await shot("hover-cover");
                songTitle.EmitSignal(Control.SignalName.MouseExited);
                await seconds(0.4);
            }

            SettingsMenu settings = SettingsMenu.Instance;
            settings.ShowMenu(true);
            await seconds(0.4);

            if (!settings.WasSkinPreviewToggled)
            {
                settings.ToggleSkinPreview();
                await seconds(0.6);
            }

            foreach (Button section in descendants<Button>(settings.GetNode("Holder/Sidebar")).Where(button => button.IsVisibleInTree()).ToList())
            {
                await click(section);
                await shot($"settings-{section.Text.ToLowerInvariant()}");
            }

            settings.ToggleSkinPreview();
            settings.HideMenu();
            await seconds(0.4);

            await captureReplays(shot);

            await play(pickMap(), 1, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing && Game.Attempt.Progress > 3000, 30, "game did not start");
            await shot("game");

            await pressKey(Key.Escape);
            await shot("game-paused");
        }
        catch (Exception exception)
        {
            log($"FAIL  screenshots: {exception.Message}");
        }
        finally
        {
            // Also reached by the early return of --shots-only
            await leaveGame();
            cleanup();
            log($"RESULT screenshots={count} folder={folder}");
            GetTree().Quit(0);
        }
    }

    #endregion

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

    private async Task uiScale()
    {
        check(Mathf.IsEqualApprox(UiScale.For(new(1280, 720)), 1), "small windows shrink the UI");
        check(Mathf.IsEqualApprox(UiScale.For(new(1920, 1080)), 1), "1080p is scaled");
        check(Mathf.IsEqualApprox(UiScale.For(new(3840, 2160)), 2), "4K does not double the UI");
        check(Mathf.IsEqualApprox(UiScale.For(new(3456, 2234)), 1.8f), "tall screens do not scale by their width");
        check(Mathf.IsEqualApprox(UiScale.For(new(3440, 1440)), 4f / 3), "ultrawide screens do not scale by their height");

        Window window = GetTree().Root;
        check(Mathf.IsEqualApprox(window.ContentScaleFactor, UiScale.For(window.Size)), $"a {window.Size} window uses {window.ContentScaleFactor}");

        await frame();
    }

    private async Task browseListsMaps()
    {
        requireOnline();

        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Maps"));

        ScrollContainer scroll = descendants<ScrollContainer>(browse).First();
        check(scroll.Size.Y > 200, $"results area is only {scroll.Size.Y}px tall");

        Container results = (Container)scroll.GetChild(0);
        await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Count() > 1, 30, "no map rows appeared");

        Label status = descendants<Label>(browse).First(label => label.Name == "Status");
        await waitUntil(() => status.Text.Contains(" of ", StringComparison.Ordinal), 30, $"status shows '{status.Text}'");

        PanelContainer row = results.GetChildren().OfType<PanelContainer>().First();
        check(row.GetGlobalRect().Size.Y > 40, "map row has no height");
        check(rectVisible(row), "first map row is not on screen");

        Control details = descendants<Control>(browse).First(control => control.Name == "Details");
        check(details.IsVisibleInTree() && details.Size.X > 250, $"details panel is hidden or {details.Size.X}px wide");

        // Selecting a map shows its details and starts the preview without another click; the jukebox goes quiet at once
        bool songWasPlaying = SoundManager.Song.Playing && !SoundManager.Song.StreamPaused;

        await click(row);
        check(SoundManager.PreviewActive, "selecting a map did not start a preview");
        check(!SoundManager.MenuMusic.Playing || SoundManager.MenuMusic.StreamPaused, "menu music plays while the preview loads");

        if (songWasPlaying)
        {
            check(SoundManager.Song.StreamPaused, "jukebox keeps playing while the preview loads");
        }

        Button download = descendants<Button>(details).First(button => button.Name == "Download");
        Button preview = descendants<Button>(details).First(button => button.Name == "Preview");
        check(rectVisible(download) && download.Text is "Download" or "▶ Open in Play", $"download button shows '{download.Text}'");

        await waitUntil(() => SoundManager.PreviewPlaying, 60, "preview never started playing");
        check(preview.Text.Contains("Stop", StringComparison.Ordinal), $"preview button shows '{preview.Text}' while playing");
        check(SoundManager.PreviewPlayer.GetPlaybackPosition() > 1, "preview starts at the beginning of the song");

        await click(preview);
        await waitUntil(() => !SoundManager.PreviewActive, 5, "Stop did not stop the preview");
        check(preview.Text.Contains("Preview", StringComparison.Ordinal), $"preview button shows '{preview.Text}' after stopping");

        if (songWasPlaying)
        {
            check(SoundManager.Song.Playing && !SoundManager.Song.StreamPaused, "jukebox did not resume after the preview");
        }

        await click(preview);
        await waitUntil(() => SoundManager.PreviewPlaying, 30, "cached preview did not play");

        // Selecting another map switches the preview to it
        PanelContainer second = results.GetChildren().OfType<PanelContainer>().ElementAt(1);
        await click(second);
        check(SoundManager.PreviewActive && !SoundManager.PreviewPlaying, "the previous preview kept playing while the next one loads");
        await waitUntil(() => SoundManager.PreviewPlaying, 60, "second map's preview never played");

        await openMenu("Home");
        await waitUntil(() => !SoundManager.PreviewActive, 5, "preview kept playing after leaving Browse");
        browse = await openMenu("Browse");

        // The mouse wheel scrolls smoothly: the list eases toward the new position instead of jumping
        Vector2 position = row.GetGlobalRect().GetCenter();
        await moveMouse(position);

        for (int i = 0; i < 3; i++)
        {
            foreach (bool pressed in new[] { true, false })
            {
                GetViewport()
                    .PushInput(
                        new InputEventMouseButton
                        {
                            Position = position,
                            GlobalPosition = position,
                            ButtonIndex = MouseButton.WheelDown,
                            Pressed = pressed,
                            Factor = 1,
                        },
                        true
                    );
            }
        }

        await frame();
        int afterOneFrame = scroll.ScrollVertical;
        await seconds(1);
        check(scroll.ScrollVertical > 100, $"wheel scrolled only {scroll.ScrollVertical}px");
        check(afterOneFrame < scroll.ScrollVertical, "wheel scrolling jumped instead of easing");

        // Reaching the end of the list loads the next page into it
        int rowsBefore = results.GetChildCount();
        ScrollBar bar = scroll.GetVScrollBar();
        scroll.ScrollVertical = (int)(bar.MaxValue - bar.Page);
        await waitUntil(() => results.GetChildCount() > rowsBefore, 30, "scrolling to the end did not load more maps");
    }

    private async Task browseDownloadOpensInPlay()
    {
        requireOnline();

        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Maps"));

        Container results = (Container)descendants<ScrollContainer>(browse).First().GetChild(0);
        await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Count() > 1, 30, "no map rows appeared");

        PanelContainer row =
            results
                .GetChildren()
                .OfType<PanelContainer>()
                .FirstOrDefault(candidate => !descendants<Label>(candidate).Any(label => label.Text == "In library"))
            ?? throw new SkipException("every listed map is already installed");

        HashSet<string> installed = [.. MapManager.Maps.Select(map => map.Name)];
        Map previouslySelected = MapManager.Selected.Value;
        Map downloaded = null;

        try
        {
            await click(row);

            Control details = descendants<Control>(browse).First(control => control.Name == "Details");
            Button download = descendants<Button>(details).First(button => button.Name == "Download");
            check(download.Text == "Download", $"download button shows '{download.Text}'");

            await click(download);
            await waitUntil(() => download.Text == "▶ Open in Play", 120, $"download did not finish (button shows '{download.Text}')");

            downloaded = MapManager.Maps.FirstOrDefault(map => !installed.Contains(map.Name));
            check(downloaded != null, "the downloaded map is not in the library");
            check(descendants<Label>(row).Any(label => label.Text == "In library"), "the row does not say In library after downloading");

            // The toast opens the map in the Play menu
            PanelContainer toast = null;
            await waitUntil(
                () =>
                    (
                        toast = descendants<PanelContainer>(SceneManager.Scene)
                            .LastOrDefault(panel =>
                                panel.Name.ToString().StartsWith("NotificationToast_", StringComparison.Ordinal)
                                && panel.MouseFilter == Control.MouseFilterEnum.Stop
                            )
                    ) != null
                    && rectVisible(toast),
                5,
                "no clickable toast after downloading"
            );
            await seconds(1);
            await click(toast);

            await waitUntil(() => mainMenu().CurrentMenu?.Name == "Play", 5, "clicking the toast did not open the Play menu");
            check(MapManager.Selected.Value?.Name == downloaded.Name, "the downloaded map is not selected in the Play menu");
        }
        finally
        {
            if (downloaded != null && !installed.Contains(downloaded.Name))
            {
                MapManager.Delete(downloaded);
                await seconds(0.5);
                SoundManager.UpdateJukeboxQueue();
            }

            if (previouslySelected != null && MapManager.Maps.Any(map => map.Name == previouslySelected.Name))
            {
                MapList.Instance.Select(previouslySelected, false);
            }

            await openMenu("Home");
        }
    }

    private async Task browseMatchesLibrary()
    {
        static Map installed(string name, int difficulty = 4, int length = 43853) =>
            new()
            {
                Name = name,
                PrettyTitle = "Artist - Song",
                CachedMappers = "mapper_other",
                Difficulty = difficulty,
                Length = length,
            };

        static Map find(Map map, string id) => BrowseMenu.FindLibraryMap([map], id, "artist - song", "Mapper", 4, 43853);

        check(find(installed("12187"), "12187") != null, "a map downloaded in Browse is not found by its id");
        check(find(installed("somebody_-_song__12187"), "12187") != null, "a Community copy of a rhythia.com map is not found");
        check(find(installed("12187"), "somebody_-_song__12187") != null, "a rhythia.com copy of a Community map is not found");
        check(find(installed("somebody_-_song__12187"), "18129") == null, "a Community copy of another upload counts as installed");
        check(find(installed("12187"), "18129") == null, "another upload with the same title counts as installed");
        check(find(installed("mapper - song"), "18129") != null, "a map imported from a file is not found by its details");
        check(find(installed("mapper - song", difficulty: 2), "18129") == null, "another difficulty counts as installed");
        check(find(installed("mapper - song", length: 90000), "18129") == null, "a map with another length counts as installed");

        // Community names come from the song, so different maps can share one
        check(find(installed("mapper_-_song"), "mapper_-_song") != null, "a map downloaded from Community is not found by its name");
        check(
            find(installed("mapper_-_song", length: 90000), "mapper_-_song") == null,
            "another map with the same Community name counts as installed"
        );
        check(
            find(installed("mapper_-_song", difficulty: 2), "mapper_-_song") == null,
            "another difficulty with the same Community name counts as installed"
        );
        check(find(installed("12187", difficulty: 2, length: 90000), "12187") != null, "a rhythia.com map that was updated is not found by its id");

        await frame();
    }

    private async Task browseCombinesFeeds()
    {
        static BrowseFeed feed(MapSource source, params double[] lengths)
        {
            var feed = new BrowseFeed { Source = source, Page = 1 };

            foreach (double length in lengths)
            {
                feed.Waiting.Enqueue(new() { Source = source, Length = length });
            }

            return feed;
        }

        static string listed(IEnumerable<OnlineMap> maps) => string.Join(' ', maps.Select(map => $"{map.Source.ToString()[0]}{map.Length}"));

        static string combine(BrowseFeed[] feeds, bool byLength, ulong now = 0)
        {
            List<OnlineMap> maps = [];

            while (BrowseFeed.Next(feeds, maps.LastOrDefault()?.Source, byLength, true, now) is BrowseFeed next)
            {
                maps.Add(next.Waiting.Dequeue());
            }

            return listed(maps);
        }

        string turns = combine([feed(MapSource.Rhythia, 1, 2, 3, 4), feed(MapSource.Community, 5, 6)], false);
        check(turns == "R1 C5 R2 C6 R3 R4", $"servers do not take turns: {turns}");

        string byLength = combine([feed(MapSource.Rhythia, 9, 4, 1), feed(MapSource.Community, 8, 7, 2)], true);
        check(byLength == "R9 C8 C7 R4 C2 R1", $"not in order of length: {byLength}");

        // A server with more pages has to load the next one first, unless it is slow or can't be reached
        BrowseFeed more = feed(MapSource.Community, 5);
        more.TotalPages = 2;
        BrowseFeed rhythia = feed(MapSource.Rhythia, 1, 2, 3);
        check(combine([rhythia, more], false) == "R1 C5", "the list went on before the next page was loaded");
        more.Loading = true;
        more.LoadingSince = 1000;
        check(combine([rhythia, more], false, 2000) == "", "the list did not wait for a loading page");
        check(combine([rhythia, more], false, 5000) == "R2 R3", "a slow server holds up the other one");
        more.Loading = false;
        more.FailedLoads = 1;
        check(combine([feed(MapSource.Rhythia, 1), more], false) == "R1", "an unreachable server holds up the other one");

        // Maps that arrive late are sorted into the list, the ones after its end stay back
        static string insert(BrowseFeed late, bool byLength, params double[] lengths)
        {
            List<OnlineMap> maps = [.. feed(MapSource.Rhythia, lengths).Waiting];
            int place = 0;

            while ((place = late.PlaceIn(maps, place, byLength, true)) >= 0)
            {
                maps.Insert(place, late.Waiting.Dequeue());
            }

            return listed(maps);
        }

        string lateTurns = insert(feed(MapSource.Community, 5, 6, 7), false, 1, 2, 3);
        check(lateTurns == "R1 C5 R2 C6 R3", $"late maps are listed as {lateTurns}");
        string lateByLength = insert(feed(MapSource.Community, 8, 7, 1), true, 9, 5, 2);
        check(lateByLength == "R9 C8 C7 R5 R2", $"late maps by length are listed as {lateByLength}");

        // Community maps copied from rhythia.com keep their id
        static OnlineMap named(MapSource source, string name, double length) =>
            new()
            {
                Source = source,
                LibraryName = name,
                Length = length,
            };
        OnlineMap original = named(MapSource.Rhythia, "12321", 90000);
        check(BrowseMenu.SameUpload(original, named(MapSource.Community, "mapper_-_song__12321", 90010)), "a copied map is not recognized");
        check(!BrowseMenu.SameUpload(original, named(MapSource.Community, "mapper_-_song__12322", 90000)), "another id is taken for the same map");
        check(
            !BrowseMenu.SameUpload(original, named(MapSource.Community, "mapper_-_song__12321", 60000)),
            "another length is taken for the same map"
        );
        check(!BrowseMenu.SameUpload(original, named(MapSource.Community, "mapper_-_song", 90000)), "a map without an id is taken for the same map");

        await frame();
    }

    private async Task browseBothSources()
    {
        requireOnline();

        SettingsItem<string> source = SettingsManager.Instance.Settings.BrowseSource;
        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Maps"));

        Container results = (Container)descendants<ScrollContainer>(browse).First().GetChild(0);
        Label status = descendants<Label>(browse).First(label => label.Name == "Status");
        LineEdit search = descendants<LineEdit>(browse).First();
        OptionButton sort = descendants<OptionButton>(browse).First(option => option.Name == "Sort");
        Button rhythia = descendants<Button>(browse).First(button => button.Name == "RhythiaSource");
        Button community = descendants<Button>(browse).First(button => button.Name == "CommunitySource");

        string[] badges() =>
            [
                .. results
                    .GetChildren()
                    .OfType<MapCard>()
                    .Where(card => !card.IsQueuedForDeletion())
                    .Select(card =>
                        string.Join('+', descendants<Label>(descendants<VBoxContainer>(card).First(box => box.Name == "Sources")).Select(l => l.Text))
                    ),
            ];

        try
        {
            source.Value = nameof(MapSource.Rhythia);
            sort.Select(1);

            await click(rhythia);
            check(source.Value == nameof(MapSource.Rhythia) && rhythia.ButtonPressed, $"the last source was turned off: {source.Value}");

            await click(community);
            check(source.Value == "Rhythia, Community", $"both sources are saved as '{source.Value}'");
            check(rhythia.ButtonPressed && community.ButtonPressed, "not both sources are shown as on");
            check(sort.Selected == 0 && sort.IsItemDisabled(1), "a sort order only rhythia.com has is still picked");

            foreach (string name in new[] { "Difficulty", "CommunityDifficulty" })
            {
                check(descendants<Button>(browse).First(button => button.Name == name).IsVisibleInTree(), $"the {name} filter is hidden");
            }

            search.Text = "camellia";
            await click(findButton(browse, "Search"));
            await waitUntil(() => status.Text.Contains(" on Community", StringComparison.Ordinal), 30, $"status shows '{status.Text}'");

            string[] found = badges();
            check(found.All(badge => badge != ""), "a map does not show its source");
            check(found.Take(6).Count(badge => badge.StartsWith("rhythia.com", StringComparison.Ordinal)) == 3, "the sources do not take turns");
            check(found.Contains("rhythia.com+Community") || found.Contains("Community+rhythia.com"), "no map is marked as being on both servers");

            // The next pages follow at the end
            int before = found.Length;
            ScrollContainer scroll = descendants<ScrollContainer>(browse).First();
            scroll.ScrollVertical = (int)scroll.GetVScrollBar().MaxValue;
            await waitUntil(() => badges().Length > before, 30, "no more maps load at the end of the list");

            await click(rhythia);
            check(source.Value == nameof(MapSource.Community), $"turning rhythia.com off left {source.Value}");
            await waitUntil(() => status.Text.Contains(" of ", StringComparison.Ordinal), 30, $"status shows '{status.Text}'");
            check(badges().All(badge => badge == ""), "maps are marked although there is one source");
        }
        finally
        {
            search.Text = "";
            sort.Select(0);
            source.Value = nameof(MapSource.Rhythia);
            await click(findButton(browse, "Search"));
            await openMenu("Home");
        }
    }

    private async Task browseCommunityMaps()
    {
        requireOnline();

        SettingsItem<string> source = SettingsManager.Instance.Settings.BrowseSource;
        HashSet<string> installed = [.. MapManager.Maps.Select(map => map.Name)];
        // Not all of them have to be maps
        string[] foldersBefore = Directory.GetDirectories(MapUtil.MapsFolder);
        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Maps"));

        Container results = (Container)descendants<ScrollContainer>(browse).First().GetChild(0);
        Label status = descendants<Label>(browse).First(label => label.Name == "Status");
        static Label stateOf(MapCard card) => descendants<Label>(card).Last();

        try
        {
            await click(descendants<Button>(browse).First(button => button.Name == "CommunitySource"));
            await click(descendants<Button>(browse).First(button => button.Name == "RhythiaSource"));
            check(source.Value == nameof(MapSource.Community), $"the chosen source is saved as {source.Value}");
            check(
                !descendants<OptionButton>(browse).First(option => option.Name == "Difficulty").IsVisibleInTree(),
                "the star filter is still shown"
            );

            await waitUntil(() => status.Text.Contains(" of ", StringComparison.Ordinal), 30, $"status shows '{status.Text}'");
            int total = int.Parse(status.Text.Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture);

            // Two difficulties at once list more than none and fewer than all
            MenuButton difficulty = descendants<MenuButton>(browse).First(button => button.Name == "CommunityDifficulty");
            difficulty.GetPopup().EmitSignal(PopupMenu.SignalName.IndexPressed, 1);
            difficulty.GetPopup().EmitSignal(PopupMenu.SignalName.IndexPressed, 2);
            check(difficulty.Text == "Easy, Medium", $"the difficulty filter shows '{difficulty.Text}'");
            await seconds(1);
            await waitUntil(() => status.Text.Contains(" of ", StringComparison.Ordinal), 30, $"filtered status shows '{status.Text}'");
            int filtered = int.Parse(status.Text.Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture);
            check(filtered > 0 && filtered < total, $"{filtered} of {total} maps are easy or medium");

            MapCard card =
                results.GetChildren().OfType<MapCard>().FirstOrDefault(card => stateOf(card).Text == "")
                ?? throw new SkipException("every listed map is already installed");

            // A preview must not leave the map in the library
            await click(card);
            await waitUntil(() => SoundManager.PreviewPlaying, 60, "the Community preview never played");
            string[] folders = Directory.GetDirectories(MapUtil.MapsFolder);
            check(folders.All(foldersBefore.Contains), "listening to a preview added a map folder");

            await moveMouse(card.GetGlobalRect().GetCenter());
            await seconds(0.4);
            Button action = descendants<Button>(card).First(button => button.Name == "Action");
            check(action.Size.X > 30, $"the card's button is {action.Size.X}px wide while hovered");
            await click(action);
            await waitUntil(() => stateOf(card).Text == "In library", 120, $"the download did not finish (card shows '{stateOf(card).Text}')");

            Map downloaded = MapManager.Maps.First(map => !installed.Contains(map.Name));
            check(downloaded.Notes.Length > 0, "the downloaded map has no notes");

            // Found again after a refresh
            await click(findButton(browse, "Search"));
            await waitUntil(
                () => results.GetChildren().OfType<MapCard>().Any(other => !other.IsQueuedForDeletion() && stateOf(other).Text == "In library"),
                30,
                "the installed map is not marked after a refresh"
            );
            card = results.GetChildren().OfType<MapCard>().First(other => !other.IsQueuedForDeletion() && stateOf(other).Text == "In library");
            action = descendants<Button>(card).First(button => button.Name == "Action");

            // Deleting asks first
            await moveMouse(card.GetGlobalRect().GetCenter());
            await seconds(0.4);
            await click(action);
            await seconds(0.3);
            OptionPopup popup = descendants<OptionPopup>(GetTree().Root).First(popup => popup.Shown);
            check(Directory.Exists(downloaded.FolderPath), "the map was deleted before confirming");
            await click(popup.Options["Cancel"]);
            await seconds(0.8);
            check(Directory.Exists(downloaded.FolderPath), "Cancel deleted the map");

            await moveMouse(card.GetGlobalRect().GetCenter());
            await seconds(0.4);
            await click(action);
            await seconds(0.3);
            popup = descendants<OptionPopup>(GetTree().Root).First(popup => popup.Shown);
            await click(popup.Options["Delete"]);
            await waitUntil(() => stateOf(card).Text == "", 5, $"the card shows '{stateOf(card).Text}' after deleting");
            check(!Directory.Exists(downloaded.FolderPath), "the map folder is still there after deleting");
            await waitUntil(() => !IsInstanceValid(popup), 5, "the popup was not removed");
        }
        finally
        {
            foreach (Map map in MapManager.Maps.Where(map => !installed.Contains(map.Name)).ToList())
            {
                MapManager.Delete(map);
            }

            PopupMenu menu = descendants<MenuButton>(browse).First(button => button.Name == "CommunityDifficulty").GetPopup();

            for (int i = 0; i < menu.ItemCount; i++)
            {
                if (menu.IsItemChecked(i))
                {
                    menu.EmitSignal(PopupMenu.SignalName.IndexPressed, i);
                }
            }

            source.Value = nameof(MapSource.Rhythia);
            await openMenu("Home");
        }
    }

    private async Task browseListsSkins()
    {
        requireOnline();

        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Skins"));

        Container results = (Container)descendants<ScrollContainer>(browse).First().GetChild(0);
        await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Any(), 30, "no colorset rows appeared");
        check(descendants<Button>(results).Any(button => button.Text is "Install" or "Installed"), "skin rows have no Install button");
        await seconds(0.2);
        PanelContainer firstRow = results.GetChildren().OfType<PanelContainer>().First(row => !row.IsQueuedForDeletion());
        check(firstRow.Size.X > results.Size.X * 0.95f, $"skin rows are {firstRow.Size.X}px of {results.Size.X}px wide");

        OptionButton type = descendants<OptionButton>(browse).First(option => option.IsVisibleInTree() && option.Name == "AssetType");
        check(type.ItemCount == 5, $"{type.ItemCount} asset types instead of 5");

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

    private async Task browseDifficultyFilter()
    {
        requireOnline();

        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Maps"));

        Container results = (Container)descendants<ScrollContainer>(browse).First().GetChild(0);
        OptionButton difficulty = descendants<OptionButton>(browse).First(option => option.Name == "Difficulty");
        OptionButton sort = descendants<OptionButton>(browse).First(option => option.Name == "Sort");
        check(sort.GetItemText(3) == "Difficulty" && sort.GetItemText(4) == "Length", "sort options are missing Difficulty or Length");

        try
        {
            difficulty.Select(4);
            difficulty.EmitSignal(OptionButton.SignalName.ItemSelected, 4);
            await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Any(row => !row.IsQueuedForDeletion()), 30, "no Expert maps listed");

            Label status = descendants<Label>(browse).First(label => label.Name == "Status");
            await waitUntil(() => status.Text.Contains(" of ", StringComparison.Ordinal), 30, $"status stuck at '{status.Text}'");
        }
        finally
        {
            difficulty.Select(0);
            difficulty.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
        }

        await openMenu("Home");
    }

    private async Task rhsNoteModel()
    {
        var settings = SettingsManager.Instance.Settings;
        string skinBefore = settings.Skin.Value;
        string meshBefore = settings.NoteMesh.Value;
        string name = "smoke rhs model";
        byte[] pack;

        // A short 8-bit mono wav click
        byte[] hitSound;

        using (var wav = new MemoryStream())
        using (var writer = new BinaryWriter(wav))
        {
            byte[] samples = [.. Enumerable.Range(0, 800).Select(i => (byte)(128 + 100 * Math.Sin(i * 0.3) * (1 - i / 800.0)))];
            writer.Write("RIFF"u8.ToArray());
            writer.Write(36 + samples.Length);
            writer.Write("WAVEfmt "u8.ToArray());
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(8000);
            writer.Write(8000);
            writer.Write((short)1);
            writer.Write((short)8);
            writer.Write("data"u8.ToArray());
            writer.Write(samples.Length);
            writer.Write(samples);
            writer.Flush();
            hitSound = wav.ToArray();
        }

        // A flat 2 wide square in two triangles, written like other programs do: Windows line ends, a face counting
        // back from the last point, and faces without uvs or normals
        string model = "mtllib other.mtl\r\nv -1 -1 0\r\nv 1 -1 0\r\nv 1 1 0\r\nv -1 1 0\r\nusemtl Material\r\nf 1 2 3\r\nf -4/ -2 -1\r\n";

        using (var stream = new MemoryStream())
        {
            using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                void add(string path, byte[] data)
                {
                    using Stream entry = archive.CreateEntry(path).Open();
                    entry.Write(data);
                }

                add(
                    "config",
                    """
                    {"NoteScale":{"Value":1},"BackgroundGridEnabled":{"Value":true},"BackgroundGridCellSize":{"Value":640},
                    "BackgroundGridCenterGap":{"Value":2200},"BackgroundGridSpeedMultiplier":{"Value":1.5},"BackgroundGridFadeFalloff":{"Value":2.7},
                    "BackgroundRed":{"Value":0},"BackgroundGreen":{"Value":0},"BackgroundBlue":{"Value":40},
                    "InterfaceTextColorRed":{"Value":255},"InterfaceTextColorGreen":{"Value":0},"InterfaceTextColorBlue":{"Value":0}}
                    """u8.ToArray()
                );
                add("noteSkin/square.obj", System.Text.Encoding.UTF8.GetBytes(model));
                add("hitSound/click.wav", hitSound);
                add("missSound/notes.txt", "not a sound"u8.ToArray());
            }

            pack = stream.ToArray();
        }

        try
        {
            string skinName = RhsSkin.Install(pack, name, "smoke", out RhsSkin.Contents contents);
            string folder = $"{Constants.USER_FOLDER}/skins/{skinName}";
            string saved = File.ReadAllText($"{folder}/{SkinManager.NOTE_MODEL}");
            check(contents.NoteModel != null && contents.Note == null, "the pack's note model was not read");
            check(
                saved.Contains("f 1/ 2/ 3/\n", StringComparison.Ordinal) && saved.Contains("f 1/ 3/ 4/\n", StringComparison.Ordinal),
                $"the note model was saved as {saved}"
            );
            check(File.Exists($"{folder}/{Path.ChangeExtension(SkinManager.NOTE_MODEL, ".mtl")}"), "the note model has no material file");
            check(
                contents.HitSound != null && contents.MissSound == null,
                "the pack's hit sound was not read, or a text file was taken for a miss sound"
            );
            check(File.ReadAllBytes($"{folder}/hit.mp3").SequenceEqual(hitSound), "the hit sound was not saved in the skin");
            check(
                contents.GameSpace == "grid"
                    && contents.Style.GridCellSize == 640
                    && contents.Style.GridCenterGap == 2200
                    && contents.Style.GridSpeed == 1.5
                    && contents.Style.GridFadeFalloff == 2.7,
                "the pack's grid settings were not read"
            );

            // Twice the cells and the gap of the usual grid: half as many tiles, floor and ceiling twice as far apart
            var grid = GD.Load<PackedScene>("res://prefabs/spaces/grid.tscn").Instantiate<spaces.Grid>();

            try
            {
                var tiles = (grid.GetNode<MeshInstance3D>("Top").Mesh as PlaneMesh).Material as StandardMaterial3D;
                grid.ApplyStyle(contents.Style);
                check(
                    Mathf.IsEqualApprox(grid.GetNode<Node3D>("Top").Position.Y, 20)
                        && Mathf.IsEqualApprox(grid.GetNode<Node3D>("Bottom").Position.Y, -20)
                        && Mathf.IsEqualApprox(tiles.Uv1Scale.X, 17)
                        && grid.GetNode<WorldEnvironment>("WorldEnvironment").Environment.FogDepthCurve < 0.1f,
                    $"the grid is {grid.GetNode<Node3D>("Top").Position.Y} high with {tiles.Uv1Scale.X} tiles and fog curve {grid.GetNode<WorldEnvironment>("WorldEnvironment").Environment.FogDepthCurve}"
                );

                grid.ApplyStyle(new SkinStyle());
                check(
                    Mathf.IsEqualApprox(grid.GetNode<Node3D>("Top").Position.Y, 10)
                        && Mathf.IsEqualApprox(tiles.Uv1Scale.X, 34)
                        && Mathf.IsEqualApprox(grid.GetNode<WorldEnvironment>("WorldEnvironment").Environment.FogDepthCurve, 0.15f),
                    "a skin without grid settings does not get the grid space's own look"
                );
            }
            finally
            {
                grid.ApplyStyle(new SkinStyle());
                grid.Free();
            }

            settings.NoteMesh.Value = "skin";
            settings.Skin.Value = skinName;
            ArrayMesh mesh = SkinManager.Instance.Skin.NoteMesh;
            Aabb bounds = mesh.GetAabb();
            check(
                mesh.GetSurfaceCount() == 1 && mesh.SurfaceGetArrayLen(0) == 6 && bounds.Size.DistanceTo(new Vector3(2, 2, 0)) < 0.01f,
                $"the notes are a mesh of {mesh.GetSurfaceCount()} surfaces, {(mesh.GetSurfaceCount() > 0 ? mesh.SurfaceGetArrayLen(0) : 0)} points, {bounds.Size} large"
            );

            settings.NoteMesh.Value = "cube";
            check(SkinManager.Instance.Skin.NoteMesh.GetAabb().Size.Z > 1, "a chosen note mesh did not win over the pack's model");

            // Without a hit sound of the player's own, the skin's plays
            if (CustomSounds.PathFor(CustomSounds.HIT) == null)
            {
                check(SkinManager.Instance.Skin.HitSoundBuffer.SequenceEqual(hitSound), "the skin does not use the pack's hit sound");
                check(
                    SoundManager.HitSound.Stream is AudioStreamWav { Data.Length: 800 },
                    $"the hit sound plays as {SoundManager.HitSound.Stream?.GetType().Name}, not the pack's wav"
                );
            }

            // The settings preview shows the skin like the game does: its background color, its grid and its HUD colors
            string spaceBefore = settings.GameSpace.Value;
            settings.GameSpace.Value = "skin";
            SettingsMenu menu = SettingsMenu.Instance;
            menu.ShowMenu(true);
            await seconds(0.4);

            if (!menu.WasSkinPreviewToggled)
            {
                menu.ToggleSkinPreview();
            }

            try
            {
                await seconds(0.5);
                var preview = (LivePreview)menu.FindChild("LivePreview", true, false);
                Label score = preview.GetParent().GetNode<Label>("PanelLeft/PanelLeftViewport/Score");
                check(
                    preview.Background != null && preview.Space is spaces.Grid,
                    $"the preview shows {(preview.Background == null ? "no background" : "a background")} over {preview.Space?.GetType().Name ?? "no space"}"
                );
                check(
                    score.LabelSettings?.FontColor is Color text && text.R > 0.9f && text.G < 0.1f,
                    $"the preview's score is colored {score.LabelSettings?.FontColor}, not the skin's red"
                );
            }
            finally
            {
                menu.ToggleSkinPreview();
                menu.HideMenu();
                await seconds(0.4);
                settings.GameSpace.Value = spaceBefore;
            }
        }
        finally
        {
            settings.NoteMesh.Value = meshBefore;
            settings.Skin.Value = skinBefore;

            foreach (string path in Directory.GetDirectories($"{Constants.USER_FOLDER}/skins"))
            {
                if (File.Exists($"{path}/{RhsSkin.MARKER_FILE}") && File.ReadAllText($"{path}/{RhsSkin.MARKER_FILE}") == "smoke")
                {
                    Directory.Delete(path, true);
                    File.Delete($"{Constants.USER_FOLDER}/colorsets/{Path.GetFileName(path)}.txt");
                }
            }
        }

        await seconds(0.1);
    }

    private async Task rhsSkinInstall()
    {
        var settings = SettingsManager.Instance.Settings;
        string skinBefore = settings.Skin.Value;
        string meshBefore = settings.NoteMesh.Value;
        string colorsBefore = settings.NoteColors.Value;
        string name = "smoke rhs skin";
        string folder = $"{Constants.USER_FOLDER}/skins/{name}";
        string colorset = $"{Constants.USER_FOLDER}/colorsets/{name}.txt";

        byte[] pack;

        using (var stream = new MemoryStream())
        {
            using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                void add(string path, byte[] data)
                {
                    using Stream entry = archive.CreateEntry(path).Open();
                    entry.Write(data);
                }

                Image image = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
                image.Fill(Colors.White);

                add(
                    "config",
                    """
                    {"ApproachRate":{"Value":42},"FadeLength":{"Value":0.3},"NoteScale":{"Value":1},"PushBack":{"Value":false},
                    "Parallax":{"Value":2},"HalfGhost":{"Value":true},"DeathSlowdown":{"Value":true},
                    "FailVignetteOpacity":{"Value":0.2},"FailVignetteColorRed":{"Value":0},"FailVignetteColorGreen":{"Value":0},"FailVignetteColorBlue":{"Value":255},
                    "BackgroundRed":{"Value":0},"BackgroundGreen":{"Value":0},"BackgroundBlue":{"Value":255},
                    "BackgroundAccentFromHitNote":{"Value":false},"BackgroundTunnelEnabled":{"Value":true},
                    "CursorColorRed":{"Value":255},"CursorColorGreen":{"Value":0},"CursorColorBlue":{"Value":0},
                    "HealthBarEnabled":{"Value":false},"RightPanelScoreEnabled":{"Value":false},"RightPanelPointsEnabled":{"Value":false},
                    "InterfaceTextColorRed":{"Value":0},"InterfaceTextColorGreen":{"Value":255},"InterfaceTextColorBlue":{"Value":0},
                    "PlayfieldComboTextColorRed":{"Value":255},"PlayfieldComboTextColorGreen":{"Value":255},"PlayfieldComboTextColorBlue":{"Value":0},
                    "PlayfieldComboTextOpacity":{"Value":0.5},"PanelOpacity":{"Value":0.5},"CursorTrailShrinkOverTime":{"Value":true},
                    "HitEffect":{"Value":"splash"},"HitEffectColorRed":{"Value":255},"HitEffectColorGreen":{"Value":255},"HitEffectColorBlue":{"Value":255},
                    "BackgroundChevronEnabled":{"Value":true},"BackgroundRaysEnabled":{"Value":true},
                    "PanelGap":{"Value":30},"PanelAngle":{"Value":0.1},"InterfaceValuesFontSize":{"Value":1.5},
                    "PlayfieldComboTextFontSize":{"Value":150},"PlayfieldComboTextVerticalPositionPercent":{"Value":50},
                    "LeftPanelGradeEnabled":{"Value":true},"LeftPanelPausesEnabled":{"Value":true},"PlayfieldGridEnabled":{"Value":true},
                    "CursorTrailGradientEnabled":{"Value":true},
                    "InterfaceLayout":{"Value":[{"Id":6,"X":0.1,"Y":0.5,"Order":0,"Panel":null,"Scale":1.5,"ScreenSpace":true,
                    "ScreenScale":0.0005,"Hidden":false,"Red":255,"Green":0,"Blue":0,"Opacity":1},{"Id":7,"Hidden":true},{"Id":1,"Hidden":true},
                    {"Id":13,"X":0.5,"Y":0.3,"ScreenSpace":true,"Hidden":false},{"Id":10,"Red":0,"Green":0,"Blue":255,"Opacity":0.8627451},
                    {"Id":5,"Hidden":true},{"Id":12,"Scale":2}]},
                    "BackgroundImages":{"Value":[{"Fit":0,"Placement":0,"CenterX":0.5,"CenterY":0.5,"ScaleX":1,"ScaleY":1,"Rotation":0,
                    "FlipHorizontal":false,"TintRed":255,"TintGreen":255,"TintBlue":255,"TintOpacity":1},{"Fit":2,"Placement":1,
                    "CenterX":0.5,"CenterY":0.5,"ScaleX":0.1,"ScaleY":0.1,"Rotation":30,"FlipHorizontal":true,"SpaceX":3,"SpaceY":0,
                    "SpaceWidth":1,"SpaceHeight":1,"TintRed":255,"TintGreen":0,"TintBlue":0,"TintOpacity":0.5}]},
                    "CursorTrailGradient":{"Value":[{"Position":1,"Red":0,"Green":0,"Blue":255},{"Position":0,"Red":255,"Green":0,"Blue":0}]}}
                    """u8.ToArray()
                );
                add("interfaceFont/font.ttf", GD.Load<FontFile>("res://fonts/Comfortaa/Comfortaa-Bold.ttf").Data);
                add("noteSkin/note.png", image.SavePngToBuffer());
                add("cursorSkin/cursor.png", image.SavePngToBuffer());
                add("cursorTrailSkin/trail.png", image.SavePngToBuffer());
                Image background = Image.CreateEmpty(64, 36, false, Image.Format.Rgb8);
                background.Fill(new Color(0.1f, 0.3f, 0.8f));
                background.FillRect(new Rect2I(0, 0, 32, 36), new Color(0.8f, 0.2f, 0.5f));
                add("backgrounds/0/background.jpg", background.SaveJpgToBuffer());
                add("backgrounds/1/sticker.png", image.SavePngToBuffer());
                add("colorSet/pink.txt", "#ff00ff,#00ffff"u8.ToArray());
            }

            pack = stream.ToArray();
        }

        try
        {
            check(throws(() => RhsSkin.Read("not a zip"u8.ToArray())), "a file that is not a zip was read as a skin pack");

            string skinName = RhsSkin.Install(pack, name, "smoke", out RhsSkin.Contents contents);
            check(skinName == name, $"installed as '{skinName}'");
            check(contents.Note != null && contents.Cursor != null && contents.Colors.Count == 2, "the pack's parts were not read");
            check(File.Exists($"{folder}/{SkinManager.NOTE_IMAGE}") && File.Exists($"{folder}/game/cursor.png"), "images were not saved");
            check(
                File.Exists($"{folder}/{SkinManager.BACKGROUND_FOLDER}/0.png") && File.Exists($"{folder}/game/cursor_trail.png"),
                "background or cursor trail was not saved"
            );
            check(
                File.ReadAllText($"{folder}/config.toml").Contains($"note_colors = \"{name}\"", StringComparison.Ordinal),
                "skin config does not use its colorset"
            );
            check(File.Exists($"{folder}/{SkinManager.FONT_FILE}.ttf"), "the pack's font was not saved");
            check(!contents.HasVideoBackground, "an image background was taken for a video");
            check(
                contents.Style.Backgrounds is [{ InSpace: false, Fit: "cover" }, { InSpace: true, Fit: "contain", Flip: true, Tint: "ff0000" }]
                    && Math.Abs(contents.Style.Backgrounds[1].Opacity - 0.5) < 0.01
                    && File.Exists($"{folder}/{SkinManager.BACKGROUND_FOLDER}/1.png"),
                "the background's layers were not read"
            );
            check(
                contents.Style.Hidden.Contains("Health") && contents.Style.Hidden.Contains("Score") && !contents.Style.Hidden.Contains("Misses"),
                $"hidden HUD parts are {string.Join(", ", contents.Style.Hidden)}"
            );
            check(File.Exists($"{folder}/{SkinManager.STYLE_FILE}"), "the HUD style was not saved");
            check(
                contents.Style.Layout
                    is [{ Part: "Misses", X: 0.1, Y: 0.5, Scale: 1.5, Color: "ff0000ff" }, { Part: "Combo", X: 0.5, Y: 0.3, Color: null }]
                    && contents.Style.Hidden.Contains("Notes")
                    && !contents.Style.ShowPauses,
                $"the HUD layout is {string.Join(", ", contents.Style.Layout.Select(element => $"{element.Part} {element.X} {element.Y} {element.Scale} {element.Color}"))}"
            );

            if (File.Exists($"{folder}/game/health.png"))
            {
                Image healthImage = Image.LoadFromFile($"{folder}/game/health.png");
                Color healthColor = healthImage.GetPixel(healthImage.GetWidth() / 2, healthImage.GetHeight() / 2);
                check(healthColor.B > 0.9f && healthColor.R < 0.1f, $"the health bar is {healthColor}, not the layout's blue");
            }
            check(
                contents.Style.HitEffect == "splash" && contents.Style.Chevrons && contents.Style.Rays && contents.Style.ShowGrade,
                "the pack's effects were not read"
            );
            check(
                contents.Style.TrailGradient.SequenceEqual(["ff0000", "0000ff"]),
                $"the trail gradient is {string.Join(", ", contents.Style.TrailGradient)}"
            );
            check(
                File.ReadAllText($"{folder}/config.toml").Contains("game_space = \"tunnel\"", StringComparison.Ordinal),
                "the space is not the tunnel"
            );

            Image cursorImage = Image.LoadFromFile($"{folder}/game/cursor.png");
            check(cursorImage.GetPixel(8, 8).IsEqualApprox(Colors.Red), $"the cursor is {cursorImage.GetPixel(8, 8)}, not tinted red");

            // Settings: applied to the profile, then put back so the test leaves the player's settings alone
            double rateBefore = settings.ApproachRate.Value;
            double fadeBefore = settings.FadeIn.Value;
            double sizeBefore = settings.NoteSize.Value;
            bool pushbackBefore = settings.Pushback.Value;
            bool halfGhostBefore = settings.HalfGhost.Value;
            bool guidesBefore = settings.GridGuides.Value;
            double parallaxBefore = settings.CameraParallax.Value;
            Color spaceColorBefore = settings.SpaceColor.Value;
            bool customSpaceBefore = settings.CustomSpaceColor.Value;
            bool hitEffectsBefore = settings.SpaceHitEffects.Value;
            string spaceBefore = settings.GameSpace.Value;
            bool slowdownBefore = settings.DeathSlowdown.Value;

            try
            {
                int applied = RhsSkin.ApplySettings(contents, settings);
                check(settings.DeathSlowdown.Value, "death slowdown was not turned on");
                check(applied == 10, $"{applied} of the pack's 10 settings were applied");
                check(settings.HalfGhost.Value && settings.GridGuides.Value, "half ghost or the playfield grid was not turned on");
                check(Math.Abs(settings.CameraParallax.Value - 0.05) < 0.001, $"parallax is {settings.CameraParallax.Value}");
                check(settings.CustomSpaceColor.Value && settings.SpaceColor.Value.IsEqualApprox(Colors.Blue), "the background color was not used");
                check(settings.GameSpace.Value == "skin", "the space does not follow the skin");
                check(settings.ApproachRate.Value == 42, $"approach rate is {settings.ApproachRate.Value}");
                check(Math.Abs(settings.FadeIn.Value - 30) < 0.001, $"fade in is {settings.FadeIn.Value}");
                check(Math.Abs(settings.NoteSize.Value - 0.875) < 0.001, $"note size is {settings.NoteSize.Value}");
                check(!settings.Pushback.Value, "pushback was not turned off");
            }
            finally
            {
                settings.ApproachRate.Value = rateBefore;
                settings.FadeIn.Value = fadeBefore;
                settings.NoteSize.Value = sizeBefore;
                settings.Pushback.Value = pushbackBefore;
                settings.HalfGhost.Value = halfGhostBefore;
                settings.DeathSlowdown.Value = slowdownBefore;
                settings.GridGuides.Value = guidesBefore;
                settings.CameraParallax.Value = parallaxBefore;
                settings.SpaceColor.Value = spaceColorBefore;
                settings.CustomSpaceColor.Value = customSpaceBefore;
                settings.SpaceHitEffects.Value = hitEffectsBefore;
                settings.GameSpace.Value = spaceBefore;
            }

            byte[] videoPack;

            using (var stream = new MemoryStream())
            {
                using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    using (Stream entry = archive.CreateEntry("config").Open())
                    {
                        entry.Write("{}"u8);
                    }

                    using (Stream entry = archive.CreateEntry("backgrounds/0/background.mp4").Open())
                    {
                        entry.Write("not really a video"u8);
                    }
                }

                videoPack = stream.ToArray();
            }

            check(RhsSkin.Read(videoPack).HasVideoBackground, "a video background was not noticed");

            check(RhsSkin.Install(pack, name, "smoke", out _) == name, "installing again made a second copy");
            check(RhsSkin.Install(pack, "default", "smoke", out _) != "default", "a pack replaced the default skin");

            settings.NoteMesh.Value = "skin";
            settings.NoteColors.Value = "skin";
            settings.Skin.Value = name;

            var skin = SkinManager.Instance.Skin;
            check(
                skin.NoteMesh.GetSurfaceCount() == 1 && skin.NoteMesh.SurfaceGetMaterial(0) is StandardMaterial3D { AlbedoTexture: not null },
                "the note image is not used for notes"
            );
            check(skin.NoteColors.Length == 2 && skin.NoteColors[0].IsEqualApprox(new Color(1, 0, 1)), "the pack's colors are not used");
            check(skin.BackgroundLayers.Count == 2, "the pack's background is not loaded");
            check(skin.HudFont != null, "the pack's font is not loaded");

            await play(pickMap(), 1, [new AutoplayModifier()]);
            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 2, 30, "the map did not start");
            check(
                runner.Camera.FindChild("BackgroundEffects", false, false) is BackgroundEffects { ScreenLayers: 1, SpaceLayers: 1 },
                "the background is not shown in game"
            );

            Grid grid = descendants<Grid>(runner).First();
            check((grid.Cursor.GetActiveMaterial(0) as StandardMaterial3D)?.AlbedoTexture == skin.CursorImage, "the game still shows the old cursor");
            check((grid.GetActiveMaterial(0) as StandardMaterial3D)?.AlbedoTexture == skin.GridImage, "the game still shows the old border");
            check((runner.Renderers[0] as NoteRenderer).NoteMultiMesh.Multimesh.Mesh == skin.NoteMesh, "the game still shows the old notes");
            Label score = runner.HudManager.GetNode<Label>("PanelLeft/PanelLeftViewport/Score");
            Label accuracy = runner.HudManager.GetNode<Label>("PanelRight/PanelRightViewport/Accuracy");
            check(accuracy.LabelSettings?.Font == skin.HudFont, "the panel texts do not use the pack's font");
            check(
                accuracy.LabelSettings.FontColor.IsEqualApprox(new Color(0, 1, 0, accuracy.LabelSettings.FontColor.A)),
                "the panel texts are not green"
            );
            check(!runner.HudManager.GetNode<Node3D>("Health").Visible && !score.Visible, "the health bar or score is still shown");
            check(accuracy.Visible || settings.SimpleHUD, "the accuracy was hidden");
            Color comboColor = runner.HudManager.GetNode<Label3D>("Combo/Label").Modulate;
            check(
                comboColor.R == 1 && comboColor.G == 1 && comboColor.B == 0 && Math.Abs(comboColor.A - 0.5f) < 0.01,
                $"the combo color is {comboColor}, not the pack's"
            );
            check(
                Math.Abs(runner.HudManager.GetNode<GeometryInstance3D>("PanelLeft").Transparency - 0.5f) < 0.01,
                "the panel opacity is not the pack's"
            );
            check(
                Math.Abs(Math.Abs(runner.PanelLeft.Transform.Basis.GetEuler().Y) - (float)(0.1 * Math.PI)) < 0.01,
                $"the panel is turned {runner.PanelLeft.Transform.Basis.GetEuler().Y}, not by the pack's angle"
            );
            check(runner.HudManager.GetNode<Label3D>("Combo/Label").FontSize == 96, "the combo number is not 1.5 times as large");
            check(accuracy.LabelSettings.FontSize > 50, $"the panel numbers are {accuracy.LabelSettings.FontSize} large, not scaled up");

            Label grade = runner.HudManager.GetNodeOrNull<Label>("PanelLeft/PanelLeftViewport/Grade");
            check(grade != null && (grade.Visible || settings.SimpleHUD) && grade.Text == "S+", $"the grade shows '{grade?.Text}'");
            check(runner.Camera.FindChild("BackgroundEffects", false, false) is BackgroundEffects, "the chevrons and rays are not drawn");
            check(
                runner.FindChild("FailVignette", false, false) is FailVignette { Visible: true } && contents.Style.FailVignetteColor == "0000ff",
                "the fail vignette is not shown"
            );

            // The layout puts the misses on the screen in red, and the combo higher up
            Vector2 screenSize = GetViewport().GetVisibleRect().Size;
            Label panelMisses = runner.HudManager.GetNode<Label>("PanelRight/PanelRightViewport/Misses");
            Label placedMisses = runner.FindChild("HudLayout", false, false)?.GetNodeOrNull<Label>("Misses");
            check(placedMisses != null, "the misses were not put on the screen");

            if (placedMisses != null && !settings.SimpleHUD)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Vector2 missesMiddle = placedMisses.Position + placedMisses.Size / 2;
                check(placedMisses.Visible && placedMisses.Text == panelMisses.Text, $"the misses on the screen show '{placedMisses.Text}'");
                check(
                    missesMiddle.DistanceTo(new Vector2(0.1f, 0.5f) * screenSize) < 2,
                    $"the misses are at {missesMiddle}, not at the left of the screen"
                );
                check(placedMisses.LabelSettings?.FontColor.IsEqualApprox(Colors.Red) == true, "the misses on the screen are not red");
                check(panelMisses.SelfModulate.A == 0, "the panel still shows the misses");
            }

            Vector2 comboOnScreen = runner.Camera.UnprojectPosition(runner.HudManager.GetNode<Label3D>("Combo/Label").GlobalPosition);
            check(
                comboOnScreen.DistanceTo(new Vector2(0.5f, 0.3f) * screenSize) < 8,
                $"the combo is at {comboOnScreen}, not where the layout puts it"
            );

            var rings = runner.Renderers[0].GetNode<MultiMeshInstance3D>("HitEffects/Rings");
            await waitUntil(() => rings.Multimesh.InstanceCount > 0, 10, "no splash showed on a hit");

            // The same skin with the break effect instead
            skin.Style.HitEffect = "break";
            var pieces = runner.Renderers[0].GetNode<MultiMeshInstance3D>("HitEffects/Pieces");
            await waitUntil(() => pieces.Multimesh.InstanceCount > 0, 10, "no pieces showed on a hit");
            skin.Style.HitEffect = "splash";
            GetViewport().GetTexture().GetImage().SavePng($"{OS.GetUserDataDir()}/smoke/rhs-game.png");
            await leaveGame();

            // The next skin without a style gets the game's own HUD back
            FontFile packFont = skin.HudFont;
            settings.Skin.Value = "default";
            await play(pickMap(), 1, [new AutoplayModifier()]);
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 0, 30, "the map did not start again");
            check(runner.HudManager.GetNode<Node3D>("Health").Visible, "the health bar stayed hidden after changing skins");
            check(runner.Camera.FindChild("BackgroundEffects", false, false) == null, "the chevrons and rays stayed after changing skins");
            check(
                Math.Abs(Math.Abs(runner.PanelLeft.Transform.Basis.GetEuler().Y) - Mathf.DegToRad(10)) < 0.01,
                "the panels stayed turned after changing skins"
            );
            check(Math.Abs(runner.HudManager.GetNode<GeometryInstance3D>("PanelLeft").Transparency) < 0.01, "the panels stayed see-through");
            check(
                runner.HudManager.GetNode<Label>("PanelRight/PanelRightViewport/Misses").SelfModulate.A == 1
                    && runner.FindChild("HudLayout", false, false)?.GetNodeOrNull("Misses") == null,
                "the misses stayed on the screen after changing skins"
            );
            check(
                runner.HudManager.GetNode<Label>("PanelRight/PanelRightViewport/Accuracy").LabelSettings?.Font != packFont,
                "the pack's font stayed after changing skins"
            );
            await leaveGame();
            settings.Skin.Value = name;

            settings.NoteMesh.Value = "squircle";
            check(
                skin.NoteMesh.SurfaceGetMaterial(0) is not StandardMaterial3D { AlbedoTexture: not null },
                "a chosen note mesh did not win over the note image"
            );
        }
        finally
        {
            settings.NoteMesh.Value = meshBefore;
            settings.NoteColors.Value = colorsBefore;
            settings.Skin.Value = skinBefore;

            foreach (string path in Directory.GetDirectories($"{Constants.USER_FOLDER}/skins"))
            {
                if (File.Exists($"{path}/{RhsSkin.MARKER_FILE}") && File.ReadAllText($"{path}/{RhsSkin.MARKER_FILE}") == "smoke")
                {
                    Directory.Delete(path, true);
                    File.Delete($"{Constants.USER_FOLDER}/colorsets/{Path.GetFileName(path)}.txt");
                }
            }
        }

        check(!Directory.Exists(folder) && !File.Exists(colorset), "test skin was not cleaned up");
        await seconds(0.1);
    }

    private async Task backgroundVideoPlays()
    {
        string video = System.Environment.GetEnvironmentVariable("RHYTHIA_TEST_VIDEO");
        video = string.IsNullOrEmpty(video) ? testVideo : video;
        requireVideoDecoder();

        var settings = SettingsManager.Instance.Settings;
        string skinBefore = settings.Skin.Value;
        string name = "smoke video skin";
        string folder = $"{Constants.USER_FOLDER}/skins/{name}";

        try
        {
            RhsSkin.CopyDirectory($"{Constants.USER_FOLDER}/skins/default", folder);
            File.WriteAllText($"{folder}/{RhsSkin.MARKER_FILE}", "smoke");
            File.Copy(video, $"{folder}/{SkinManager.BACKGROUND_VIDEO}{Path.GetExtension(video).ToLowerInvariant()}", true);

            settings.Skin.List.Values.Add(name);
            settings.Skin.Value = name;
            check(SkinManager.Instance.Skin.BackgroundVideo != null, "the skin's video was not found");

            await play(pickMap(), 1, [new AutoplayModifier()]);
            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 0, 30, "the map did not start");

            var background = runner.Camera.FindChild("BackgroundEffects", false, false) as BackgroundEffects;
            check(background != null, "the video is not shown in game");

            VideoBackground playing = background.Video;
            check(playing?.Texture?.GetWidth() > 0, "the video has no picture");

            int shown = playing.ShownFrames;
            double time = playing.ShownTime;
            await seconds(1);
            check(playing.ShownFrames > shown, "the video does not move");
            check(Math.Abs(playing.ShownTime - time - 1) < 0.25, $"the video moved {playing.ShownTime - time:0.00}s in a second");
            GetViewport().GetTexture().GetImage()?.SavePng($"{OS.GetUserDataDir()}/smoke/video-game.png");
            await leaveGame();
        }
        finally
        {
            settings.Skin.Value = skinBefore;
            settings.Skin.List.Values.Remove(name);

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    /// <summary>
    /// A minute at 30 frames a second. The top half shows the frame's number, as 16 columns that are white for a 1, the
    /// lowest bit first; the bottom half is red, green and blue. Exported builds don't contain it, so tools/test_build.py
    /// says where it is.
    /// </summary>
    private static string testVideo =>
        $"{System.Environment.GetEnvironmentVariable("RHYTHIA_TEST_DATA") ?? ProjectSettings.GlobalizePath("res://tools/test-data")}/video.mp4";

    private static void requireVideoDecoder()
    {
        if (!VideoBackground.Supported)
        {
            throw new SkipException("the video decoder was not downloaded");
        }
    }

    /// <summary>
    /// The number drawn in the frame on screen, or -1 without a window, where textures have no picture
    /// </summary>
    private static int frameNumber(VideoBackground video)
    {
        if (DisplayServer.GetName() == "headless")
        {
            return -1;
        }

        using Image image = video.Texture.GetImage();
        int number = 0;

        for (int bit = 0; bit < 16; bit++)
        {
            number |= image.GetPixel((int)((bit + 0.5) * image.GetWidth() / 16), image.GetHeight() / 4).R > 0.5f ? 1 << bit : 0;
        }

        return number;
    }

    private async Task videoFiles()
    {
        requireVideoDecoder();
        string folder = $"{Constants.USER_FOLDER}/smoke-videos";
        Directory.CreateDirectory(folder);

        try
        {
            double[] times = VideoFile.Check(testVideo);
            check(times?.Length == 1800 && Math.Abs(times[^1] - 1799 / 30.0) < 0.001, $"wrong frame times ({times?.Length}, {times?[^1]})");

            byte[] good = File.ReadAllBytes(testVideo);

            // A song renamed to .mp4 looks like this: no track is a video
            byte[] noVideo = [.. good];

            for (int at = noVideo.AsSpan().IndexOf("vide"u8); at >= 0; at = noVideo.AsSpan().IndexOf("vide"u8))
            {
                "soun"u8.CopyTo(noVideo.AsSpan(at));
            }

            foreach (
                (string name, byte[] data) in new[] { ("text", "not a video"u8.ToArray()), ("empty", []), ("cut", good[..20000]), ("song", noVideo) }
            )
            {
                string path = $"{folder}/{name}.mp4";
                File.WriteAllBytes(path, data);
                bool turnedAway = false;

                try
                {
                    VideoFile.Check(path);
                }
                catch (Exception)
                {
                    turnedAway = true;
                }

                check(turnedAway, $"{name}.mp4 was not turned away");
            }

            File.Copy(testVideo, $"{folder}/good.mp4", true);
            using var video = VideoBackground.Open($"{folder}/good.mp4", false);
            check(video != null, "the test video does not open");
            check(video.Size == new Vector2(320, 180) && Math.Abs(video.Length - 60) < 0.05, $"wrong format: {video.Size}, {video.Length}s");

            // Back and forth, to the last frame and past it
            foreach (double time in new[] { 10.01, 3.01, 59.99, 0.0, 30.01, 30.5, 29.9, 100.0 })
            {
                int expected = Math.Min((int)(time * 30 + 0.001), 1799);

                for (int i = 0; i < 100 && Math.Abs(video.ShownTime * 30 - expected) > 0.5; i++)
                {
                    video.Update(time);
                    await seconds(0.02);
                }

                check(Math.Abs(video.ShownTime * 30 - expected) < 0.5, $"at {time}s the frame of {video.ShownTime}s shows");
                check(
                    frameNumber(video) is int number && (number == -1 || number == expected),
                    $"at {time}s frame {frameNumber(video)} shows, not {expected}"
                );
            }

            VideoBackground.CloseFolder(folder);
            check(video.Closed, "the video still plays from a folder that is being replaced");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private async Task mapVideo()
    {
        requireVideoDecoder();
        var settings = SettingsManager.Instance.Settings;
        Map map = pickMap();
        string path = MapUtil.VideoPath(map);
        double dim = settings.VideoDim.Value;
        bool on = settings.MapVideos.Value;

        if (File.Exists(path))
        {
            throw new SkipException("the test map already has a video");
        }

        BackgroundEffects background() => Game.Instance.Runner.Camera.FindChild("BackgroundEffects", false, false) as BackgroundEffects;

        // At most two frames of the video, or of a slow game, beside the song
        async Task inTime(string when, double speed = 1)
        {
            await seconds(0.3);
            VideoBackground video = background().MapVideo;
            double late = (Game.Attempt.Progress - Game.Attempt.AudioOffset) / 1000 - video.ShownTime;
            check(late > -0.05 && late < 0.07 + 0.05 * speed, $"{when} the video is {late:0.000}s behind the song");
            int number = frameNumber(video);
            check(number == -1 || number == (int)Math.Round(video.ShownTime * 30), $"{when} frame {number} shows at {video.ShownTime:0.000}s");
        }

        try
        {
            File.Copy(testVideo, path);
            settings.VideoDim.Value = 30;
            settings.MapVideos.Value = true;
            await play(map, 1, [new AutoplayModifier()]);
            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 0, 30, "the map did not start");
            check(background()?.MapVideo != null, "the map's video is not shown");
            await inTime("while playing");
            GetViewport().GetTexture().GetImage()?.SavePng($"{OS.GetUserDataDir()}/smoke/map-video.png");

            // It takes whether to play
            runner.Pause(false);
            await inTime("when paused");
            int shown = background().MapVideo.ShownFrames;
            await seconds(0.5);
            check(background().MapVideo.ShownFrames == shown, "the video plays on when the game is paused");
            runner.Pause(true);
            await inTime("after a pause");

            double before = Game.Attempt.Progress;
            runner.Seek(before + 8000);
            await inTime("after a jump ahead");
            runner.Seek(before);
            await inTime("after a jump back");

            VideoBackground kept = background().MapVideo;
            Game.Instance.Restart();
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 0, 30, "the map did not restart");
            check(background().MapVideo == kept && !kept.Closed, "the video was opened again for a restart");
            await inTime("after a restart");
            await leaveGame();
            check(kept.Closed, "the video stayed open after the game");

            await play(map, 1.5, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing && Game.Attempt.Hits > 0, 30, "the map did not start");
            await inTime("at 1.5x speed", 1.5);
            await leaveGame();

            string exported = $"{Constants.USER_FOLDER}/export/{map.Name}.phxm";
            bool exportedBefore = File.Exists(exported);
            MapParser.ExportEncode(map);

            using (ZipArchive archive = ZipFile.OpenRead(exported))
            {
                check(archive.GetEntry("video.mp4")?.Length == new FileInfo(testVideo).Length, "the exported map has no video");
            }

            if (!exportedBefore)
            {
                File.Delete(exported);
            }

            map.VideoOff = true;
            await play(map, 1, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing, 30, "the map did not start");
            check(background()?.MapVideo == null, "the video shows though it is off for this map");
            await leaveGame();
            map.VideoOff = false;

            settings.MapVideos.Value = false;
            await play(map, 1, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing, 30, "the map did not start");
            check(background()?.MapVideo == null, "the video shows though map videos are off");
            await leaveGame();
        }
        finally
        {
            map.VideoOff = false;
            settings.MapVideos.Value = on;
            settings.VideoDim.Value = dim;
            await leaveGame();
            File.Delete(path);
        }
    }

    /// <summary>
    /// Plays with a skin the player installed and saves a screenshot, to compare how it looks
    /// </summary>
    private async Task installedSkinScreenshot()
    {
        string name = System.Environment.GetEnvironmentVariable("RHYTHIA_TEST_SKIN");

        if (string.IsNullOrEmpty(name) || !Directory.Exists($"{Constants.USER_FOLDER}/skins/{name}"))
        {
            throw new SkipException("RHYTHIA_TEST_SKIN is not set to an installed skin");
        }

        var settings = SettingsManager.Instance.Settings;
        string skinBefore = settings.Skin.Value;

        try
        {
            settings.Skin.Value = name;
            await play(pickMap(), 1, [new AutoplayModifier()]);
            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 3, 30, "the map did not start");
            await seconds(1);
            GetViewport().GetTexture().GetImage().SavePng($"{OS.GetUserDataDir()}/smoke/skin-game.png");
            await leaveGame();
        }
        finally
        {
            settings.Skin.Value = skinBefore;
        }
    }

    private async Task skinPackScreenshots()
    {
        string list = System.Environment.GetEnvironmentVariable("RHYTHIA_TEST_PACKS");

        if (string.IsNullOrEmpty(list))
        {
            throw new SkipException("RHYTHIA_TEST_PACKS is not set");
        }

        string[] packs = list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Directory.CreateDirectory($"{OS.GetUserDataDir()}/smoke/packs");
        SettingsManager.Save();
        string profileBefore = SettingsManager.GetCurrentProfile();
        string[] profilesBefore = Directory.GetFiles($"{Constants.USER_FOLDER}/profiles");

        for (int i = 0; i < packs.Length; i++)
        {
            string skin = RhsSkin.Install(File.ReadAllBytes(packs[i]), $"smoke-pack-{i}", "smoke", out RhsSkin.Contents contents);

            try
            {
                // Like installing from Browse: the pack's settings go into a profile of their own
                SettingsManager.SetCurrentProfile(skin);
                var settings = SettingsManager.Instance.Settings;
                RhsSkin.ApplySettings(contents, settings);
                settings.Skin.List.Values.Add(skin);
                settings.Skin.Value = skin;

                await play(pickMap(), 1, [new AutoplayModifier()]);
                Runner runner = Game.Instance.Runner;
                await waitUntil(() => runner.Playing && Game.Attempt.Hits > 3, 30, "the map did not start");
                await seconds(1);
                GetViewport().GetTexture().GetImage().SavePng($"{OS.GetUserDataDir()}/smoke/packs/{i}.png");
                await leaveGame();

                // The same skin in the settings preview
                SettingsMenu menu = SettingsMenu.Instance;
                menu.ShowMenu(true);
                await seconds(0.4);

                if (!menu.WasSkinPreviewToggled)
                {
                    menu.ToggleSkinPreview();
                }

                await seconds(1.5);
                var panel = menu.GetNode<Control>("SkinPreviewPanel");
                Rect2I area = new((Vector2I)panel.GetGlobalRect().Position, (Vector2I)panel.GetGlobalRect().Size);
                GetViewport().GetTexture().GetImage().GetRegion(area).SavePng($"{OS.GetUserDataDir()}/smoke/packs/{i}-preview.png");
                menu.ToggleSkinPreview();
                menu.HideMenu();
                await seconds(0.4);
            }
            finally
            {
                SettingsManager.SetCurrentProfile(profileBefore);
                SettingsManager.Load();
                SettingsMenu.Instance?.UpdateProfileSelection();

                foreach (string profile in Directory.GetFiles($"{Constants.USER_FOLDER}/profiles").Except(profilesBefore))
                {
                    File.Delete(profile);
                }

                SettingsManager.Instance.Settings.Skin.List.Values.Remove(skin);
                Directory.Delete($"{Constants.USER_FOLDER}/skins/{skin}", true);
                File.Delete($"{Constants.USER_FOLDER}/colorsets/{skin}.txt");
            }
        }
    }

    private async Task previewSkinScreenshots()
    {
        string list = System.Environment.GetEnvironmentVariable("RHYTHIA_TEST_PREVIEW_SKINS");

        if (string.IsNullOrEmpty(list))
        {
            throw new SkipException("RHYTHIA_TEST_PREVIEW_SKINS is not set");
        }

        var settings = SettingsManager.Instance.Settings;
        string skinBefore = settings.Skin.Value;
        SettingsMenu menu = SettingsMenu.Instance;
        Directory.CreateDirectory($"{OS.GetUserDataDir()}/smoke/preview");

        try
        {
            menu.ShowMenu(true);
            await seconds(0.4);

            if (!menu.WasSkinPreviewToggled)
            {
                menu.ToggleSkinPreview();
            }

            foreach (string name in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                settings.Skin.Value = name;
                await seconds(1.5);

                var preview = (LivePreview)menu.FindChild("LivePreview", true, false);
                SkinProfile skin = SkinManager.Instance.Skin;

                if (VideoBackground.Supported && skin.BackgroundVideo != null)
                {
                    check(preview.Background?.Video != null, $"{name}: the preview does not play the skin's video");
                }

                // Clean captures: earlier tests' toasts and the now-playing card would cover the preview
                foreach (
                    CanvasItem toast in SceneManager
                        .Scene.GetChildren()
                        .OfType<CanvasItem>()
                        .Where(node => node.Name.ToString().StartsWith("NotificationToast_", StringComparison.Ordinal))
                )
                {
                    toast.Visible = false;
                }

                NowPlayingPopup.Instance?.Visible = false;

                await seconds(0.2);
                var panel = menu.GetNode<Control>("SkinPreviewPanel");
                Rect2I area = new((Vector2I)panel.GetGlobalRect().Position, (Vector2I)panel.GetGlobalRect().Size);
                Image window = GetViewport().GetTexture().GetImage();
                window.GetRegion(area).SavePng($"{OS.GetUserDataDir()}/smoke/preview/{name}.png");
                window.SavePng($"{OS.GetUserDataDir()}/smoke/preview/{name}-window.png");
            }

            menu.ToggleSkinPreview();
            menu.HideMenu();
            await seconds(0.4);
        }
        finally
        {
            settings.Skin.Value = skinBefore;
        }
    }

    private async Task browseInstallsSkinPack()
    {
        requireOnline();

        var settings = SettingsManager.Instance.Settings;
        string skinBefore = settings.Skin.Value;
        string profileBefore = SettingsManager.GetCurrentProfile();
        string[] foldersBefore = Directory.GetDirectories($"{Constants.USER_FOLDER}/skins");
        string[] profilesBefore = Directory.GetFiles($"{Constants.USER_FOLDER}/profiles");
        SettingsManager.Save();

        Panel browse = await openMenu("Browse");
        await click(findButton(browse, "Skins"));

        Container results = (Container)descendants<ScrollContainer>(browse).First().GetChild(0);
        OptionButton type = descendants<OptionButton>(browse).First(option => option.Name == "AssetType");

        try
        {
            check(type.Selected == 0, "the asset type is not Skins (.rhs)");

            // Wait for the list to settle so the button clicked is not on a row that is being replaced
            Label status = descendants<Label>(browse).First(label => label.Name == "Status");
            await waitUntil(
                () => status.Text.EndsWith("assets", StringComparison.Ordinal) && !status.Text.StartsWith("No", StringComparison.Ordinal),
                30,
                $"no skin packs listed: '{status.Text}'"
            );
            await seconds(0.3);

            Button install = descendants<Button>(results)
                .First(button => button.Text == "Install" && button.IsVisibleInTree() && !button.IsQueuedForDeletion());
            await click(install);
            await waitUntil(() => install.Text is "Installed" or "Retry", 60, $"install stuck at '{install.Text}'");
            check(install.Text == "Installed", "installing the skin pack failed");

            string installed = Directory
                .GetDirectories($"{Constants.USER_FOLDER}/skins")
                .Except(foldersBefore)
                .Select(Path.GetFileName)
                .FirstOrDefault();
            check(installed != null, "no skin folder was made");
            check(settings.Skin.Value == installed, $"selected skin is '{settings.Skin.Value}' instead of '{installed}'");
            check(settings.Skin.List.Values.Contains(installed), "the skin is not in the Skin list");

            // A pack with settings gets its own profile, which becomes the current one
            if (File.Exists($"{Constants.USER_FOLDER}/profiles/{installed}.json"))
            {
                check(SettingsManager.GetCurrentProfile() == installed, "the pack's settings profile is not the current one");
            }
            else
            {
                check(SettingsManager.GetCurrentProfile() == profileBefore, "the profile changed for a pack without settings");
            }

            var settingsMenu = SettingsMenu.Instance;
            OptionButton skinOption = (OptionButton)((Control)settingsMenu.FindChild("Skin", true, false)).FindChild("OptionButton", true, false);
            check(
                Enumerable.Range(0, skinOption.ItemCount).Any(i => skinOption.GetItemText(i) == installed),
                "the skin is missing from the settings dropdown"
            );
        }
        finally
        {
            foreach (string profile in Directory.GetFiles($"{Constants.USER_FOLDER}/profiles").Except(profilesBefore))
            {
                File.Delete(profile);
            }

            if (SettingsManager.GetCurrentProfile() != profileBefore)
            {
                SettingsManager.SetCurrentProfile(profileBefore);
                SettingsManager.Load();
                SettingsMenu.Instance?.UpdateProfileSelection();
            }

            settings.Skin.Value = skinBefore;

            foreach (string folder in Directory.GetDirectories($"{Constants.USER_FOLDER}/skins").Except(foldersBefore))
            {
                settings.Skin.List.Values.Remove(Path.GetFileName(folder));
                Directory.Delete(folder, true);
                File.Delete($"{Constants.USER_FOLDER}/colorsets/{Path.GetFileName(folder)}.txt");
            }

            SettingsMenu.Instance?.RefreshList(settings.Skin);
            await click(findButton(browse, "Maps"));
            await openMenu("Home");
        }
    }

    /// <summary>
    /// The menu is cached and leaves the tree while a map plays; anything that only subscribed in _Ready used to go deaf
    /// </summary>
    private async Task menusAfterPlaying()
    {
        await play(pickMap(), 1, [new AutoplayModifier()]);
        await waitUntil(() => Game.Instance.Runner.Playing && Game.Attempt.Hits > 0, 30, "the map did not start");
        await leaveGame();

        check(NowPlayingPopup.Instance != null, "the now-playing card lost its instance");

        MapList list = MapList.Instance;
        int all = list.Maps.Count;

        try
        {
            MapFilters.Reset();
            MapFilters.FavoritesOnly = true;
            MapFilters.NotifyChanged();
            check(list.Maps.Count != all || all == 0 || list.Maps.All(map => map.Favorite), "the map list ignored a filter change");
        }
        finally
        {
            MapFilters.Reset();
        }
    }

    private static bool throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }

    private async Task sortByDateAdded()
    {
        if (MapManager.Maps.Count < 2)
        {
            throw new SkipException("needs two installed maps");
        }

        Panel play = await openMenu("Play");
        Button sort = play.GetNode<Button>("SubTopBar/HBoxContainer/Sort");
        string sortButtons = "Panel/MarginContainer/VBoxContainer/SortTypeButtons";
        MapList list = MapList.Instance;
        MapList.SortType originalSort = list.Sorting.Value;
        bool originalAscending = list.Ascending.Value;

        try
        {
            await sortByDateAddedChecks(sort, sortButtons, list);
        }
        finally
        {
            list.Sorting.Value = originalSort;
            list.Ascending.Value = originalAscending;
            sort.ButtonPressed = false;

            // The checks save the settings file, so save the restored sort too
            SettingsManager.Save();
        }
    }

    private async Task sortByDateAddedChecks(Button sort, string sortButtons, MapList list)
    {
        await click(sort);

        // The saved sort comes back on launch, so start from another one
        if (list.Sorting.Value == MapList.SortType.DateAdded)
        {
            await click(sort.GetNode<Button>($"{sortButtons}/Alphabetical"));
        }

        await click(sort.GetNode<Button>($"{sortButtons}/DateAdded"));

        check(list.Sorting.Value == MapList.SortType.DateAdded, "Date Added did not change the sorting");
        check(!list.Ascending.Value, "Date Added does not list the newest maps first");
        check(
            sort.GetNode<Label>("Panel/MarginContainer/VBoxContainer/HBoxContainer/VBoxContainer/SortOrder").Text == "Newest first",
            "order label does not say Newest first"
        );

        List<Map> unfavorited = [.. list.Maps.Where(map => !map.Favorite)];

        for (int i = 1; i < unfavorited.Count; i++)
        {
            check(unfavorited[i - 1].DateAdded >= unfavorited[i].DateAdded, $"'{unfavorited[i].PrettyTitle}' is listed after an older map");
        }

        Map newest = MapManager
            .Maps.Where(map => !map.Favorite)
            .OrderByDescending(map => map.DateAdded)
            .ThenByDescending(map => map.Id)
            .FirstOrDefault();

        if (newest != null && unfavorited.Count > 0)
        {
            check(unfavorited[0].DateAdded == newest.DateAdded, "the newest map is not at the top");
        }

        // The choice is saved and comes back when the settings are loaded again, as on the next launch
        var settings = SettingsManager.Instance.Settings;
        check(settings.MapSort.Value == "DateAdded" && !settings.MapSortAscending.Value, "the chosen sort is not stored in the settings");
        SettingsManager.Save();
        settings.MapSort.Value = "Alphabetical";
        SettingsManager.Load();
        await seconds(0.2);
        check(list.Sorting.Value == MapList.SortType.DateAdded && !list.Ascending.Value, "the saved sort was not restored");
        check(sort.GetNode<Button>($"{sortButtons}/DateAdded").Disabled, "the restored sort is not marked in the sort menu");
        check(
            sort.GetNode<Label>("Panel/MarginContainer/VBoxContainer/HBoxContainer/VBoxContainer/SortOrder").Text == "Newest first",
            "order label does not match the restored sort"
        );

        // Toggling the order shows the oldest maps first
        await click(sort.GetNode<Button>("Panel/MarginContainer/VBoxContainer/HBoxContainer/Sort"));
        check(list.Ascending.Value, "the order button did not switch to oldest first");
        check(
            sort.GetNode<Label>("Panel/MarginContainer/VBoxContainer/HBoxContainer/VBoxContainer/SortOrder").Text == "Oldest first",
            "order label does not say Oldest first"
        );

        // Picking another sort goes back to its natural order: alphabetical, A to Z
        await click(sort.GetNode<Button>($"{sortButtons}/Alphabetical"));
        check(list.Sorting.Value == MapList.SortType.Alphabetical && list.Ascending.Value, "Alphabetical did not go back to A to Z");
    }

    private Task mapFolderNames()
    {
        // Only asks for the paths: importing such a file would delete the library if this broke
        foreach (string name in new[] { null, "", " ", ".", "..", "a/..", "a/b", "../maps" })
        {
            check(MapUtil.FolderFor(name) == null, $"\"{name}\" gets the folder {MapUtil.FolderFor(name)}");
        }

        check(MapUtil.FolderFor("feat. someone") == $"{MapUtil.MapsFolder}/feat. someone", "a normal name does not get its own folder");

        foreach (string path in new[] { "", MapUtil.MapsFolder, $"{MapUtil.MapsFolder}/", $"{MapUtil.MapsFolder}/a/..", Constants.USER_FOLDER })
        {
            check(!MapUtil.IsInsideLibrary(path), $"\"{path}\" counts as a map folder");
        }

        check(MapUtil.IsInsideLibrary($"{MapUtil.MapsFolder}/a"), "a map folder does not count as one");
        check(MapUtil.IsInsideLibrary($"{MapUtil.MapsFolder}/..a"), "a map folder starting with dots does not count as one");

        return Task.CompletedTask;
    }

    private Task rhmCovers()
    {
        string path = $"{Constants.USER_FOLDER}/cache/smoke-cover.rhm";
        Directory.CreateDirectory(Path.GetDirectoryName(path));

        (string ImagePath, string Entry)[] cases =
        [
            ("null", null),
            ("\"\"", null),
            ("\"art.png\"", null),
            ("\"art.png\"", "cover"),
            ("\"art.png\"", "art.png"),
        ];

        try
        {
            foreach ((string imagePath, string entry) in cases)
            {
                File.Delete(path);

                using (ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create))
                {
                    void add(string name, byte[] data)
                    {
                        using Stream stream = archive.CreateEntry(name).Open();
                        stream.Write(data);
                    }

                    add(
                        "map",
                        System.Text.Encoding.UTF8.GetBytes(
                            $$"""
                            {"Title": "Artist - Song", "Mappers": ["Mapper"], "Difficulty": 1, "CustomDifficultyName": "Easy",
                            "AudioFileName": "audio", "ImagePath": {{imagePath}}, "Notes": [{"Time": 1000, "X": 1, "Y": 1}]}
                            """
                        )
                    );
                    add("audio", [1, 2, 3, 4]);

                    if (entry != null)
                    {
                        add(entry, [5, 6, 7]);
                    }
                }

                Map map = MapParser.RHM(path);

                check(map.Notes.Length == 1 && map.AudioBuffer.Length == 4, "the map was not read");
                check((map.CoverBuffer?.Length ?? 0) == (entry != null ? 3 : 0), $"wrong cover with ImagePath {imagePath} and entry {entry}");
            }
        }
        finally
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private Task brokenMapKeepsInstalled()
    {
        string work = $"{Constants.USER_FOLDER}/cache/smoke-phxm";
        // Windows leaves the dot and space off the folder
        string file = $"{work}/smoke-replace. .phxm";
        string installed = MapUtil.FolderFor("smoke-replace. ");

        void pack(string artist, bool broken)
        {
            File.Delete(file);
            using ZipArchive archive = ZipFile.Open(file, ZipArchiveMode.Create);

            void add(string name, byte[] data)
            {
                using Stream stream = archive.CreateEntry(name).Open();
                stream.Write(data);
            }

            string metadata = $$"""
                {"ID": "x", "Artist": "{{artist}}", "Title": "Song", "Mappers": ["Mapper"], "Difficulty": 1, "DifficultyName": "Easy",
                "Length": 1000, "HasAudio": false, "HasCover": false, "HasVideo": false, "AudioExt": "mp3"}
                """;

            add("metadata.json", System.Text.Encoding.UTF8.GetBytes(metadata));
            // Version, one note, then the note itself: time, whole positions, x and y
            add("objects.phxmo", broken ? [12, 0, 0, 0, 1, 0, 0, 0] : [12, 0, 0, 0, 1, 0, 0, 0, 232, 3, 0, 0, 0, 1, 1]);
        }

        Directory.CreateDirectory(work);

        try
        {
            pack("First", false);
            Map map = MapParser.PHXM(file);
            check(map.Artist == "First" && Directory.Exists(installed), "the map was not installed");
            check(map.FolderPath == installed && map.Name == Path.GetFileName(installed), $"the map is called {map.Name} in {map.FolderPath}");
            check(
                !OperatingSystem.IsWindows() || Directory.GetDirectories(MapUtil.MapsFolder).Any(folder => Path.GetFileName(folder) == map.Name),
                $"no folder is called {map.Name}"
            );

            pack("Broken", true);
            bool refused = false;

            try
            {
                MapParser.PHXM(file);
            }
            catch (Exception)
            {
                refused = true;
            }

            check(refused, "the broken map was accepted");
            check(MapParser.PHXMFolder(installed)?.Artist == "First", "the broken map replaced the installed one");

            pack("Second", false);
            MapParser.PHXM(file);
            check(MapParser.PHXMFolder(installed)?.Artist == "Second", "a good map did not replace the installed one");
            check(
                !Directory
                    .GetDirectories(MapUtil.MapsFolder, ".importing-*")
                    .Concat(Directory.GetDirectories(MapUtil.MapsFolder, ".replaced-*"))
                    .Any(),
                "temporary folders were left behind"
            );
        }
        finally
        {
            Directory.Delete(work, true);

            if (Directory.Exists(installed))
            {
                Directory.Delete(installed, true);
            }
        }

        return Task.CompletedTask;
    }

    private Task importBackup()
    {
        string work = $"{Constants.USER_FOLDER}/cache/smoke-import";
        string source = $"{work}/source";
        string destination = $"{work}/destination";
        string backup = $"{work}/backup";

        static void write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        try
        {
            write($"{source}/data.db", "their database");
            write($"{source}/pbs/song", "their score");
            write($"{source}/maps/new/metadata.json", "new map");
            write($"{source}/maps/same/metadata.json", "same map");
            write($"{source}/logs/log.txt", "log");
            write($"{destination}/data.db", "my database");
            write($"{destination}/data.db-wal", "my changes");
            write($"{destination}/pbs/song", "my score");
            write($"{destination}/pbs/mine", "only mine");
            Directory.CreateDirectory($"{destination}/maps/same");
            File.Copy($"{source}/maps/same/metadata.json", $"{destination}/maps/same/metadata.json");

            RhythiaImport.Copy(source, destination, backup);

            check(File.ReadAllText($"{destination}/data.db") == "their database", "the database was not imported");
            check(File.ReadAllText($"{destination}/pbs/song") == "their score", "the score was not imported");
            check(File.ReadAllText($"{destination}/maps/new/metadata.json") == "new map", "the map was not imported");
            check(File.ReadAllText($"{destination}/pbs/mine") == "only mine", "a file that only this game has changed");
            check(!File.Exists($"{destination}/data.db-wal"), "changes of the old database would be applied to the new one");
            check(!Directory.Exists($"{destination}/logs"), "logs were imported");

            check(File.ReadAllText($"{backup}/data.db") == "my database", "the old database was not kept");
            check(File.ReadAllText($"{backup}/data.db-wal") == "my changes", "the old database's changes were not kept");
            check(File.ReadAllText($"{backup}/pbs/song") == "my score", "the old score was not kept");
            check(!Directory.Exists($"{backup}/maps"), "a map that is the same in both was backed up");
        }
        finally
        {
            Directory.Delete(work, true);
        }

        return Task.CompletedTask;
    }

    private async Task profileNameTaken()
    {
        string name = "smoke-taken";
        string path = $"{Constants.USER_FOLDER}/profiles/{name}.json";
        string current = SettingsManager.GetCurrentProfile();
        LineEdit edit = descendants<LineEdit>(SettingsMenu.Instance).First(edit => edit.Name == "ProfileEdit");
        bool visible = edit.Visible;

        try
        {
            File.WriteAllText(path, "{}");
            edit.EmitSignal(LineEdit.SignalName.TextSubmitted, name);
            await frame();

            check(File.ReadAllText(path) == "{}", "the profile was overwritten");
            check(SettingsManager.GetCurrentProfile() == current, "the current profile changed");
        }
        finally
        {
            SettingsManager.SetCurrentProfile(current);
            edit.Visible = visible;
            File.Delete(path);
        }
    }

    private Task skinConfigKept()
    {
        string path = $"{Constants.USER_FOLDER}/skins/{SettingsManager.Instance.Settings.Skin.Value}/config.toml";
        string before = File.ReadAllText(path);

        try
        {
            string edited = $"# A comment, then a typo\nnote_colors = = \"x\"\n{before}";
            File.WriteAllText(path, edited);
            SkinManager.Save();
            check(File.ReadAllText(path) == edited, "the config was rewritten");
        }
        finally
        {
            File.WriteAllText(path, before);
        }

        return Task.CompletedTask;
    }

    private async Task scoreSaveFails()
    {
        Map map = pickMap();
        // A folder where the file is first written makes every attempt to save fail
        string blocker = $"{Leaderboard.Folder}/{map.Name}.tmp";
        Directory.CreateDirectory(blocker);

        try
        {
            Game.Play(map, 1, 0, new CameraLock(), [new NoFailModifier()]);
            await waitUntil(() => SceneManager.Scene is Game && Game.Instance.Runner?.Playing == true, 30, "game did not load");
            await seconds(0.5);
            Game.Instance.Runner.GiveUp();
            await waitUntil(() => SceneManager.Scene is Results, 5, "the results screen did not show");
        }
        finally
        {
            Directory.Delete(blocker);

            if (Game.Attempt?.ReplayPath is string replay)
            {
                File.Delete(replay);
            }

            await leaveGame();
        }
    }

    /// <summary>
    /// Writes the files of a small map without a song into <paramref name="folder"/>
    /// </summary>
    private static void writeMapFolder(string folder, string title)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(
            $"{folder}/metadata.json",
            $$"""
            {"ID": "x", "Artist": "Smoke", "Title": "{{title}}", "Mappers": ["Mapper"], "Difficulty": 1, "DifficultyName": "Easy",
            "Length": 1000, "HasAudio": false, "HasCover": false, "HasVideo": false, "AudioExt": "mp3"}
            """
        );
        // Version, one note, then the note itself: time, whole positions, x and y
        File.WriteAllBytes($"{folder}/objects.phxmo", [12, 0, 0, 0, 1, 0, 0, 0, 232, 3, 0, 0, 0, 1, 1]);
    }

    private Task librarySync()
    {
        string[] names = ["smoke-sync-broken", "smoke-sync-changed", "smoke-sync-new", "smoke-sync-empty"];
        string upper = $"{Constants.USER_FOLDER}/cache/SMOKE-UPPER.PHXM";
        string folder(int index) => $"{MapUtil.MapsFolder}/{names[index]}";
        Map find(int index) => MapManager.Maps.Find(map => map.Name == names[index]);
        int updates = 0;
        void count(Map map) => updates++;
        MapManager.MapUpdated += count;

        try
        {
            int before = MapManager.Maps.Count;
            writeMapFolder(folder(0), "Broken later");
            writeMapFolder(folder(1), "Before");
            MapCache.Load(true);
            check(find(0) != null && find(1) != null, "new map folders were not added");

            // The broken one is synced first
            File.Delete($"{folder(0)}/objects.phxmo");
            writeMapFolder(folder(1), "After");
            writeMapFolder(folder(2), "New");
            Directory.CreateDirectory(folder(3));
            MapCache.Load(true);
            check(find(0) == null, "a map without notes stayed in the library");
            check(Directory.Exists(folder(0)), "the files of the broken map were deleted");
            check(find(1)?.Title == "After", "a changed map was not updated after a broken one");
            check(find(2) != null, "a new map was not added after a broken one");
            check(MapManager.Maps.Count == before + 2, $"{MapManager.Maps.Count - before} maps were added, not 2");

            updates = 0;
            _ = new Map("", [new Note(0, 1000, 0, 0)], null, "", "Ti\u0007tle");
            check(updates == 0, "reading a map told the menus that the library changed");

            ZipFile.CreateFromDirectory(folder(2), upper);
            check(MapParser.Decode(upper)?.Title == "New", "a map file with an uppercase extension was not read");
        }
        finally
        {
            MapManager.MapUpdated -= count;
            File.Delete(upper);

            foreach (string name in names.Append("SMOKE-UPPER"))
            {
                if (Directory.Exists($"{MapUtil.MapsFolder}/{name}"))
                {
                    Directory.Delete($"{MapUtil.MapsFolder}/{name}", true);
                }
            }

            MapCache.Load(true);
            MapList.Instance?.UpdateMaps();
        }

        return Task.CompletedTask;
    }

    private async Task mapsMoved()
    {
        var settings = SettingsManager.Instance.Settings;
        bool record = settings.RecordReplays.Value;
        string replay = null;
        string pack = $"{MapUtil.MapsFolder}/smoke-pack";
        string[] names = ["smoke-move-a", "smoke-move-b"];
        string top(int index) => $"{MapUtil.MapsFolder}/{names[index]}";
        Map find(int index) => MapManager.Maps.Find(map => map.Name == names[index]);

        try
        {
            writeMapFolder(top(0), "Moved");
            writeMapFolder(top(1), "Nested");
            MapCache.Load(true);
            int count = MapManager.Maps.Count;
            int[] ids = [find(0).Id, find(1).Id];

            for (int i = 0; i < names.Length; i++)
            {
                Map map = find(i);
                (map.Favorite, map.LocalOffset, map.PlayCount, map.Collection) = (true, 12, 7, "Smoke");
                MapManager.Update(map);
            }

            settings.RecordReplays.Value = true;
            await play(find(0), 1, [new NoFailModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing, 30, "the map did not start");
            await seconds(0.7);
            Game.Instance.Runner.GiveUp();
            replay = Game.Attempt.ReplayPath;
            await leaveGame();
            originalPlayCounts.Remove(find(0));
            check(new Replay(replay).Valid, "no replay was recorded");
            int plays = find(0).PlayCount;

            // One goes into a pack, the other into a folder with its own name, where the old folder still exists
            Directory.CreateDirectory(pack);
            Directory.Move(top(0), $"{pack}/{names[0]}");
            Directory.Move(top(1), $"{pack}/{names[1]}");
            Directory.CreateDirectory(top(1));
            Directory.Move($"{pack}/{names[1]}", $"{top(1)}/{names[1]}");
            string[] moved = [$"{pack}/{names[0]}", $"{top(1)}/{names[1]}"];
            MapCache.Load(true);
            check(MapManager.Maps.Count == count, $"the library went from {count} to {MapManager.Maps.Count} maps");

            for (int i = 0; i < names.Length; i++)
            {
                Map map = find(i);
                check(map?.Id == ids[i] && map.FolderPath == moved[i], $"{names[i]} is at {map?.FolderPath}");
                check(
                    map.Favorite && map.LocalOffset == 12 && map.PlayCount == (i == 0 ? plays : 7) && map.Collection == "Smoke",
                    $"{names[i]} lost its favorite, offset, play count or collection"
                );
                map.ForgetContent();
                check(map.Notes.Length == 1, $"the notes of {names[i]} are not read from its new folder");
                check(map.CoverPath == $"{moved[i]}/cover.png", $"the cover of {names[i]} is looked for at {map.CoverPath}");
            }

            Replay afterMove = new(replay);
            check(afterMove.Valid && afterMove.MapFilePath == moved[0], $"the replay looks for its map at {afterMove.MapFilePath}");

            // A second folder with the same name must not take over the entry
            writeMapFolder($"{pack}/other/{names[0]}", "Copy");
            MapCache.Load(true);
            check(find(0).FolderPath == moved[0] && find(0).Title == "Moved", "a folder with the same name took over the map");

            // Gone for good: the entry goes, the folder that has its name and holds another map stays
            Directory.Delete(moved[1], true);
            writeMapFolder($"{top(1)}/smoke-move-c", "Kept");
            MapCache.Load(true);
            check(find(1) == null, "a deleted map stayed in the library");
            check(File.Exists($"{top(1)}/smoke-move-c/objects.phxmo"), "another map was deleted with it");

            Directory.Delete($"{pack}/other", true);
            Directory.Move(moved[0], top(0));
            MapCache.Load(true);
            check(find(0)?.Id == ids[0] && find(0).FolderPath == top(0) && find(0).Favorite, "moving the map back lost its entry");
        }
        finally
        {
            settings.RecordReplays.Value = record;
            await leaveGame();

            foreach (string file in new[] { replay, $"{Leaderboard.Folder}/{names[0]}" })
            {
                if (file != null)
                {
                    File.Delete(file);
                }
            }

            foreach (string folder in new[] { pack, top(0), top(1) })
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }

            MapCache.Load(true);
            MapList.Instance?.UpdateMaps();
        }
    }

    private async Task startTimeInput()
    {
        const double length = 200_000;

        foreach (
            (string text, double expected) in new[]
            {
                ("1:30", 90_000),
                ("0:05", 5_000),
                ("12.5", 12_500),
                ("12,5", 12_500),
                ("50%", 100_000),
                ("9:00", length),
                ("-4", 0),
                ("", 0),
                ("abc", 0),
            }
        )
        {
            double time = util.Misc.ParseTimeInput(text, length);
            check(Math.Abs(time - expected) < 0.01, $"'{text}' was read as {time} ms");
        }

        await openMenu("Play");
        Map map = pickMap();
        MapList.Instance.Select(map, false);
        await waitUntil(() => MapInfo.Instance.InfoContainer?.Map == map, 5, "the map was not selected");

        try
        {
            Node holder = MapInfo.Instance.InfoContainer.GetNode("Actions/ScrollContainer/Holder/Play");
            var box = holder.GetNode<LineEdit>("LineEdit");
            var slider = holder.GetNode<HSlider>("HSlider");

            // What dragging the slider and letting go of it does
            slider.Value = 0.5;
            double dragged = Lobby.StartFrom;
            check(Math.Abs(dragged - map.Length / 2.0) < map.Length * 0.02, $"the slider set {dragged} of {map.Length}");
            slider.EmitSignal(Slider.SignalName.DragEnded, true);
            check(Math.Abs(Lobby.StartFrom - dragged) < 1, $"letting go of the slider moved the start from {dragged} to {Lobby.StartFrom}");

            box.Text = "0:07";
            box.EmitSignal(LineEdit.SignalName.TextSubmitted, box.Text);
            check(Math.Abs(Lobby.StartFrom - 7000) < 1, $"0:07 set {Lobby.StartFrom}");
        }
        finally
        {
            Lobby.SetStartFrom(0);
        }
    }

    private async Task resultsKeys()
    {
        var settings = SettingsManager.Instance.Settings;
        string restart = settings.KeyRestart.Value;
        string pause = settings.KeyPause.Value;

        async Task finish()
        {
            await waitUntil(() => SceneManager.Scene is Game game && game.IsInsideTree() && game.Runner.Playing, 30, "the map did not start");
            await seconds(0.5);
            Game.Instance.Runner.Stop();
            await waitUntil(() => SceneManager.Scene is Results results && results.IsInsideTree(), 10, "the results did not show");
            await seconds(0.4);
        }

        try
        {
            settings.KeyRestart.Value = "J";
            settings.KeyPause.Value = "K";
            await play(pickMap(), 1, [new AutoplayModifier()]);
            await finish();

            SettingsMenu.Instance.ShowMenu();
            await frame();
            await pressKey(Key.J);
            await pressKey(Key.Escape);
            await seconds(0.6);
            check(!SettingsManager.Shown, "Escape did not close the settings");
            check(SceneManager.Scene is Results, "a key pressed in the settings left the results");

            await pressKey(Key.Quoteleft);
            await seconds(0.6);
            check(SceneManager.Scene is Results, "the old restart key still retries");

            await pressKey(Key.J);
            await finish();

            await pressKey(Key.K);
            await waitUntil(() => SceneManager.Scene is MainMenu, 5, "the rebound pause key did not leave the results");
        }
        finally
        {
            settings.KeyRestart.Value = restart;
            settings.KeyPause.Value = pause;
            SettingsMenu.Instance.HideMenu();
            await leaveGame();
        }
    }

    private async Task userFolderCancel()
    {
        string pointer = File.ReadAllText(Constants.USER_FOLDER_POINTER);
        string other = Directory.CreateTempSubdirectory("rhythia-smoke-").FullName;
        var setting = SettingsManager.Instance.Settings.SetUserFolderPath;
        static OptionPopup shown() => SceneManager.Root.GetChildren().OfType<OptionPopup>().LastOrDefault(popup => popup.Shown);

        try
        {
            SettingsMenu.Instance.ShowMenu();
            setting.Value = other;
            await waitUntil(() => shown() != null, 5, "the popup did not show");
            check(File.ReadAllText(Constants.USER_FOLDER_POINTER) == pointer, "the folder changed before the choice");

            shown().Options["Cancel"].EmitSignal(BaseButton.SignalName.Pressed);
            await frame();
            await frame();
            check(setting.Value == Constants.USER_FOLDER, $"the setting still shows {setting.Value}");
            check(File.ReadAllText(Constants.USER_FOLDER_POINTER) == pointer, "the folder changed though it was cancelled");
            check(SettingsMenu.Instance.Visible, "the settings did not come back");

            setting.Value = other;
            await waitUntil(() => shown() != null, 5, "the popup did not show again");
            await pressKey(Key.Escape);
            await frame();
            check(setting.Value == Constants.USER_FOLDER, $"after Escape the setting shows {setting.Value}");
            check(File.ReadAllText(Constants.USER_FOLDER_POINTER) == pointer, "the folder changed though it was closed with Escape");
        }
        finally
        {
            File.WriteAllText(Constants.USER_FOLDER_POINTER, pointer);
            SettingsMenu.Instance.HideMenu();
            Directory.Delete(other);
        }
    }

    private async Task deleteFromBrowse()
    {
        string name = "smoke-delete";
        writeMapFolder($"{MapUtil.MapsFolder}/{name}", "Delete");

        try
        {
            MapCache.Load(true);
            MapList.Instance.UpdateMaps();
            Map map = MapManager.Maps.Find(map => map.Name == name);
            MapList.Instance.Select(map, false);
            await openMenu("Browse");

            MapManager.Delete(map);
            await seconds(0.5);
            check(((MainMenu)SceneManager.Scene).CurrentMenu.Name == "Browse", "deleting the selected map left Browse");
            check(MapManager.Selected.Value?.Name != name, "the deleted map is still selected");
        }
        finally
        {
            if (Directory.Exists($"{MapUtil.MapsFolder}/{name}"))
            {
                Directory.Delete($"{MapUtil.MapsFolder}/{name}", true);
                MapCache.Load(true);
            }
        }
    }

    private async Task skinChangeAfterGrid()
    {
        await openMenu("Play");
        MapList list = MapList.Instance;
        MapList.ListLayout layout = list.Layout;
        bool reached = false;
        void last(SkinProfile skin) => reached = true;

        try
        {
            list.UpdateLayout(MapList.ListLayout.Grid);
            await seconds(0.3);
            list.UpdateLayout(MapList.ListLayout.List);
            await seconds(0.3);

            SkinManager.Instance.Loaded += last;
            SkinManager.Instance.EmitSignal(SkinManager.SignalName.Loaded, SkinManager.Instance.Skin);
            check(reached, "a skin change stopped at a map button that no longer exists");
        }
        finally
        {
            SkinManager.Instance.Loaded -= last;
            list.UpdateLayout(layout);
        }
    }

    private async Task longToast()
    {
        Task toast = ToastNotification.Notify(new string('W', 300), 1, autoTraslate: false);
        await frame();
        check(!toast.IsFaulted, $"a long first word failed: {toast.Exception?.InnerException?.Message}");
    }

    private Task coverLinks()
    {
        try
        {
            OnlineCovers.Remember("smoke-cover", "https://static.rhythia.com/a b.png");
            check(OnlineCovers.Get("smoke-cover") == "https://static.rhythia.com/a%20b.png", $"the link is {OnlineCovers.Get("smoke-cover")}");
            OnlineCovers.Remember("smoke-cover", "https://static.rhythia.com/a%20b.png");
            check(OnlineCovers.Get("smoke-cover") == "https://static.rhythia.com/a%20b.png", "a link was escaped twice");
        }
        finally
        {
            OnlineCovers.Forget("smoke-cover");
        }

        return Task.CompletedTask;
    }

    private Task wavSongs()
    {
        static byte[] wav(int channels, int bits, byte[] samples, bool loop = false)
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);
            writer.Write("RIFF"u8);
            writer.Write(0);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)channels);
            writer.Write(44100);
            writer.Write(44100 * channels * bits / 8);
            writer.Write((short)(channels * bits / 8));
            writer.Write((short)bits);
            // An odd length is followed by an empty byte
            writer.Write("LIST"u8);
            writer.Write(3);
            writer.Write(new byte[4]);
            writer.Write("data"u8);
            writer.Write(samples.Length);
            writer.Write(samples);

            if (loop)
            {
                writer.Write("smpl"u8);
                writer.Write(60);
                writer.Write(new byte[28]);
                writer.Write(1);
                writer.Write(new byte[8]);
                writer.Write(0);
                writer.Write(10);
                writer.Write(500);
                writer.Write(new byte[4]);
            }

            writer.Flush();
            return stream.ToArray();
        }

        byte[] samples = new byte[48000];
        new Random(3).NextBytes(samples);

        foreach ((int channels, int bits, bool loop) in new[] { (1, 16, false), (2, 16, false), (2, 8, false), (2, 24, false), (2, 16, true) })
        {
            byte[] file = wav(channels, bits, samples, loop);
            var ours = (AudioStreamWav)util.Audio.LoadStream(file);
            AudioStreamWav godot = AudioStreamWav.LoadFromBuffer(file);
            string kind = $"{channels} channels with {bits} bits{(loop ? " and a loop" : "")}";
            check(ours.Format == godot.Format && ours.Stereo == godot.Stereo && ours.MixRate == godot.MixRate, $"{kind}: another format");
            check(ours.LoopMode == godot.LoopMode && ours.LoopEnd == godot.LoopEnd, $"{kind}: another loop");
            check(Math.Abs(ours.GetLength() - godot.GetLength()) < 0.0001, $"{kind}: {ours.GetLength()}s instead of {godot.GetLength()}s");
            check(
                ours.Data.Length == godot.Data.Length && ours.Data.Zip(godot.Data).Count(pair => pair.First != pair.Second) < ours.Data.Length / 100,
                $"{kind}: other samples"
            );
        }

        return Task.CompletedTask;
    }

    private async Task keysWhileTyping()
    {
        var settings = SettingsManager.Instance.Settings;
        bool pushback = settings.Pushback.Value;
        LineEdit field = new() { Name = "SmokeField" };

        try
        {
            await play(pickMap(), 1, [new AutoplayModifier(), new FlashlightModifier()]);
            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 0, 30, "the map did not start");

            await pressKey(Key.P);
            check(settings.Pushback.Value != pushback, "the pushback key does nothing");
            await pressKey(Key.P);

            Game.Instance.AddChild(field);
            field.GrabFocus();
            await pressKey(Key.P);
            check(settings.Pushback.Value == pushback, "typing into a text field changed pushback");
            field.QueueFree();
            await frame();

            SettingsMenu.Instance.ShowMenu();
            await pressKey(Key.P);
            check(settings.Pushback.Value == pushback, "a key changed pushback behind the settings");
            SettingsMenu.Instance.HideMenu();
            await frame();

            // An import that finishes now must leave the song alone
            AudioStream song = SoundManager.Song.Stream;
            Map other = MapManager.Maps.Find(map => map.Name != Game.Attempt.Map.Name);
            MapParser.Instance.EmitSignal(MapParser.SignalName.MapsImportFinished, new[] { other });
            await seconds(0.5);
            check(SoundManager.Song.Stream == song && SoundManager.Song.Playing, "an import replaced the song that is being played");

            // The flashlight changes as fast at any frame rate
            runner.Pause(false);
            Grid grid = runner.Renderers.Count > 0 ? descendants<Grid>(Game.Instance).First() : null;
            float after(int fps)
            {
                grid.FlashlightSprite.PixelSize = 0.1f;

                for (int i = 0; i < fps / 2; i++)
                {
                    grid.Process(1.0 / fps, Game.Attempt);
                }

                return grid.FlashlightSprite.PixelSize;
            }

            check(Math.Abs(after(60) - after(360)) < 0.0005, $"the flashlight is {after(60)} at 60 fps and {after(360)} at 360 fps");
        }
        finally
        {
            settings.Pushback.Value = pushback;
            SettingsMenu.Instance.HideMenu();
            await leaveGame();
        }
    }

    private async Task mapOffsetSaved()
    {
        Map map = pickMap();
        int before = map.LocalOffset;
        int updates = 0;
        void count(Map updated) => updates++;

        await play(map, 1, [new AutoplayModifier()]);
        await waitUntil(() => Game.Instance.Runner.Playing && Game.Attempt.Hits > 0, 30, "the map did not start");
        MapManager.MapUpdated += count;

        try
        {
            for (int i = 0; i < 5; i++)
            {
                GetViewport()
                    .PushInput(
                        new InputEventMouseButton
                        {
                            ButtonIndex = before > 0 ? MouseButton.WheelDown : MouseButton.WheelUp,
                            Pressed = true,
                            ShiftPressed = true,
                            AltPressed = true,
                        }
                    );
                await frame();
            }

            int wanted = before > 0 ? before - 5 : before + 5;
            check(map.LocalOffset == wanted && Game.Attempt.Map.LocalOffset == wanted, $"the offset is {map.LocalOffset}, not {wanted}");
            check(updates == 0, $"the map list was rebuilt {updates} times");
            await waitUntil(() => DatabaseService.Connection.Get<Map>(map.Id).LocalOffset == wanted, 2, "the offset was not saved");
        }
        finally
        {
            MapManager.MapUpdated -= count;
            map.LocalOffset = before;
            MapManager.Update(map);
            await leaveGame();
        }
    }

    private async Task previewStops()
    {
        SettingsMenu menu = SettingsMenu.Instance;
        bool toggled = menu.WasSkinPreviewToggled;
        LivePreview preview = descendants<LivePreview>(menu).First();
        int starts = 0;
        void count() => starts++;

        try
        {
            menu.ShowMenu();

            if (!toggled)
            {
                menu.ToggleSkinPreview();
            }

            await seconds(0.5);
            preview.Restarted += count;
            menu.HideMenu();
            await seconds(0.6);
            menu.ShowMenu();
            await seconds(0.3);
            check(starts == 1, "the preview kept running while the settings were closed");
        }
        finally
        {
            preview.Restarted -= count;

            if (menu.WasSkinPreviewToggled != toggled)
            {
                menu.ToggleSkinPreview();
            }

            menu.HideMenu();
        }
    }

    private async Task libraryReload()
    {
        Map map = pickMap();
        bool favorite = map.Favorite;
        await openMenu("Play");
        MapList.Instance.Select(map, false);
        await waitUntil(() => MapInfo.Instance.InfoContainer?.Map == map, 5, "the map was not selected");

        try
        {
            // What happens after a download or an import
            MapCache.Load(false);
            MapList.Instance.UpdateMaps();
            await frame();

            check(MapManager.GetMapById(map.Id) == map, "the library has another object for the selected map");
            check(MapManager.GetMapByFolder($"{Constants.USER_FOLDER}/maps/{map.Name}") == map, "the map is not found by its folder");

            MapInfo.Instance.InfoContainer.Map.Favorite = !favorite;
            MapManager.Update(MapInfo.Instance.InfoContainer.Map);
            check(MapManager.GetMapById(map.Id).Favorite != favorite, "the library did not get the new favorite");

            MapManager.Update(MapManager.GetMapById(map.Id));
            check(DatabaseService.Connection.Find<Map>(map.Id).Favorite != favorite, "the favorite was overwritten");
        }
        finally
        {
            map.Favorite = favorite;
            MapManager.Update(map);
        }
    }

    private async Task restartAtTheEnd()
    {
        try
        {
            await play(pickMap(), 1, [new AutoplayModifier()]);
            Game.Instance.Runner.Stop();
            await frame();
            Game.Instance.Restart();
            await seconds(1);

            check(SceneManager.Scene is Game, $"ended up in {SceneManager.Scene.GetType().Name}");
            check(Game.Instance.Runner.Playing && !Game.Attempt.Stopped, "the new attempt is not running");
        }
        finally
        {
            await leaveGame();
        }
    }

    private async Task nowPlayingPopup()
    {
        Map map =
            MapManager.Maps.FirstOrDefault(map =>
                map.Cover != Map.DefaultCover && File.Exists($"{MapUtil.MapsFolder}/{map.Name}/audio.{map.AudioExt}")
            ) ?? throw new SkipException("needs an installed map with a cover and audio");
        await openMenu("Home");
        SoundManager.PlayJukebox(map, false);
        await seconds(0.5);

        NowPlayingPopup popup = NowPlayingPopup.Instance;
        check(popup != null && popup.Visible, "no now playing card on Home");
        check(popup.Map == map, "the card shows a different map");
        // Not map.Cover: the map list unloads the covers it does not show, and the next read makes a new texture
        check(popup.CoverTexture != null && popup.CoverTexture != Map.DefaultCover, "the card does not show the cover");

        Rect2 screen = popup.GetViewportRect();
        check(screen.Encloses(popup.GetGlobalRect()), "the card is not fully on screen");

        // It fades out by itself
        await waitUntil(() => !popup.Visible, 10, "the card did not go away");

        // Other tabs stay clean
        await openMenu("Play");
        SoundManager.PlayJukebox(map, false);
        await seconds(0.5);
        check(!popup.Visible, "the card showed outside Home");

        await openMenu("Home");
    }

    private async Task jukeboxHoverCover()
    {
        Map map =
            MapManager.Maps.FirstOrDefault(map =>
                map.Cover != Map.DefaultCover && File.Exists($"{MapUtil.MapsFolder}/{map.Name}/audio.{map.AudioExt}")
            ) ?? throw new SkipException("needs an installed map with a cover and audio");
        MainMenu menu = mainMenu();
        await openMenu("Home");
        SoundManager.PlayJukebox(map, false);
        await waitUntil(() => NowPlayingPopup.Instance == null || !NowPlayingPopup.Instance.Visible, 10, "now playing card stayed");

        JukeboxPanel jukebox = menu.Jukebox;
        Button title = jukebox.GetNode<Button>("Title/GoTo");

        title.EmitSignal(Control.SignalName.MouseEntered);
        await seconds(0.4);
        check(jukebox.HoverCoverShown, "the cover did not slide up on hover");

        Control cover = (Control)menu.FindChild("HoverCover", false, false);
        check(cover != null && cover.GetGlobalRect().End.Y <= jukebox.GlobalPosition.Y + 16, "the cover is not above the jukebox bar");

        title.EmitSignal(Control.SignalName.MouseExited);
        await seconds(0.4);
        check(!jukebox.HoverCoverShown, "the cover stayed after the mouse left");

        check(!jukebox.HoverCoverIsPlaceholder, "the no-cover placeholder showed for a map with a cover");

        // A map without a cover gets a placeholder instead of nothing
        Map coverless = MapManager.Maps.FirstOrDefault(map => map.Cover == Map.DefaultCover);

        if (coverless != null)
        {
            jukebox.UpdateMap(coverless);
            title.EmitSignal(Control.SignalName.MouseEntered);
            await seconds(0.4);
            check(jukebox.HoverCoverShown, "nothing slid up for a map without a cover");
            check(jukebox.HoverCoverIsPlaceholder, "the no-cover placeholder did not show");
            title.EmitSignal(Control.SignalName.MouseExited);
            await seconds(0.4);
            jukebox.UpdateMap(map);
        }

        // Not on other tabs
        await openMenu("Play");
        title.EmitSignal(Control.SignalName.MouseEntered);
        await seconds(0.4);
        check(!jukebox.HoverCoverShown, "the cover showed outside Home");
        title.EmitSignal(Control.SignalName.MouseExited);
        await openMenu("Home");
    }

    private async Task modifierColumns()
    {
        Panel play = await openMenu("Play");

        // The panel is part of the selected map's info
        MapList.Instance.Select(pickMap(), false);
        await waitUntil(() => descendants<Modifiers>(play).Any(), 5, "no modifiers panel in Play");

        Modifiers modifiers = descendants<Modifiers>(play).FirstOrDefault();
        check(modifiers != null, "no modifiers panel in Play");

        HBoxContainer container = descendants<HBoxContainer>(modifiers).First(box => box.GetChildren().OfType<VBoxContainer>().Any());
        List<VBoxContainer> columns = [.. container.GetChildren().OfType<VBoxContainer>()];
        int buttons = columns.Sum(column => column.GetChildren().OfType<Button>().Count());

        check(buttons == Rhythia.Modifiers.Length, $"expected {Rhythia.Modifiers.Length} modifier buttons, found {buttons}");
        check(columns.All(column => column.GetChildCount() <= 3), "a column holds more than three modifiers");
        check(columns.Count == (Rhythia.Modifiers.Length + 2) / 3, "modifiers are not packed into columns of three");

        ScrollContainer scroll = container.GetParent<ScrollContainer>();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        check(
            container.Size.X <= scroll.Size.X + 1 && container.Size.Y <= scroll.Size.Y + 1,
            $"the modifiers need {container.Size} and have {scroll.Size}"
        );
    }

    private async Task extrasLinks()
    {
        MainMenu menu = mainMenu();
        Panel extras = await openMenu("Extras");
        Node credits = extras.GetNode("Contributors/ScrollContainer/VBoxContainer");

        check(credits.GetChild(0).Name == "AhPlace2", "AhPlace2 is not credited first");
        check(credits.HasNode("RhythiaHeader"), "no Rhythia contributors heading");
        check(!menu.TopBar.GetNode<Control>("LinkButtons/Discord").Visible, "the Rhythia Discord button is still shown");

        string feedback = (string)menu.TopBar.GetNode("LinkButtons/Feedback/Button").Get("Link");
        check(feedback.StartsWith("https://github.com/AhPlace2/RhythiaPlus", StringComparison.Ordinal), $"feedback still goes to {feedback}");

        await openMenu("Home");
    }

    private async Task livePreview()
    {
        SettingsMenu settings = SettingsMenu.Instance;
        SettingsProfile profile = SettingsManager.Instance.Settings;
        double fov = profile.FoV.Value;
        double cursorScale = profile.CursorScale.Value;

        settings.ShowMenu(true);
        await seconds(0.4);

        if (!settings.WasSkinPreviewToggled)
        {
            settings.ToggleSkinPreview();
        }

        try
        {
            LivePreview preview = (LivePreview)settings.FindChild("LivePreview", true, false);
            check(preview != null, "no live preview");

            await seconds(1);
            check(preview.VisibleNotes > 0, "the preview shows no notes");

            Camera3D camera = preview.GetParent().GetNode<Camera3D>("Camera3D");
            MeshInstance3D cursor = preview.GetParent().GetNode<MeshInstance3D>("Grid/Cursor");

            profile.FoV.Value = 90;
            profile.CursorScale.Value = 2;
            await seconds(0.2);

            check(Mathf.IsEqualApprox(camera.Fov, 90), "the preview camera ignores the field of view");
            check(Mathf.IsEqualApprox(cursor.Scale.X, 2), "the preview cursor ignores the cursor scale");

            Vector2 before = preview.CursorPosition;
            await seconds(0.3);
            check(preview.CursorPosition != before, "the preview cursor does not move");
        }
        finally
        {
            profile.FoV.Value = fov;
            profile.CursorScale.Value = cursorScale;
            settings.ToggleSkinPreview();
            settings.HideMenu();
            await seconds(0.4);
        }
    }

    private async Task hudPreview()
    {
        SettingsMenu settings = SettingsMenu.Instance;
        SettingsProfile profile = SettingsManager.Instance.Settings;
        bool superSimple = profile.SuperSimpleHUD.Value;
        bool guides = profile.GridGuides.Value;

        settings.ShowMenu(true);
        await seconds(0.4);

        if (!settings.WasSkinPreviewToggled)
        {
            settings.ToggleSkinPreview();
        }

        try
        {
            HudPreview hud = (HudPreview)settings.FindChild("HudPreview", true, false);
            check(hud != null, "no HUD preview");

            Node root = hud.GetParent().GetParent();
            bool sawPopup = false;
            bool sawDamage = false;

            await waitUntil(
                () =>
                {
                    sawPopup |= hud.Popups > 0;
                    sawDamage |= hud.Health < 100;
                    return hud.Hits > 0 && hud.Misses > 0 && sawPopup && sawDamage;
                },
                8,
                $"HUD preview did not play: {hud.Hits} hits, {hud.Misses} misses, popups {sawPopup}, damage {sawDamage}"
            );

            Label score = root.GetNode<Label>("PanelLeft/PanelLeftViewport/Score");
            check(score.Text != "0" && score.Text != "", $"score label shows '{score.Text}'");

            profile.SuperSimpleHUD.Value = !superSimple;
            profile.GridGuides.Value = !guides;
            await seconds(0.1);

            check(root.GetNode<Label3D>("Title/Label").Visible == superSimple, "super simple HUD does not apply to the preview at once");
            check(root.GetNode<Node3D>("Grid/GridGuides").Visible == !guides, "grid guides do not apply to the preview at once");
        }
        finally
        {
            profile.SuperSimpleHUD.Value = superSimple;
            profile.GridGuides.Value = guides;
            settings.ToggleSkinPreview();
            settings.HideMenu();
            await seconds(0.4);
        }
    }

    private async Task discordPresence()
    {
        Map map = MapManager.Maps.FirstOrDefault(map => !map.Ephemeral);
        check(map != null, "no map to test with");

        string known = OnlineCovers.Get(map.Name);

        try
        {
            OnlineCovers.Forget(map.Name);
            Discord.ListeningTo(map);

            check(Discord.Presence.Type == DiscordRPC.ActivityType.Listening, "the menu song is not shown as listening");
            check(Discord.Presence.Details == map.PrettyTitle.Trim(), $"details show '{Discord.Presence.Details}'");
            check(Discord.Presence.Assets.LargeImageKey == "rhythia_plus", "maps without an online cover do not use the Rhythia Plus icon");
            check(Discord.Presence.Buttons?.FirstOrDefault()?.Url == Discord.DOWNLOAD_URL, "no download button");

            const string cover = "https://static.rhythia.com/beatmap-img-test";
            OnlineCovers.Remember(map.Name, cover);
            Discord.ListeningTo(map);

            check(Discord.Presence.Assets.LargeImageKey == cover, "the map's online cover is not shown");
            check(Discord.Presence.Assets.SmallImageKey == "rhythia_plus", "the Rhythia Plus icon is not the small image");

            Discord.InMenus();
            check(Discord.Presence.Details == "In the menus", "presence does not go back to the menus");
        }
        finally
        {
            OnlineCovers.Forget(map.Name);

            if (known != null)
            {
                OnlineCovers.Remember(map.Name, known);
            }
        }

        await frame();
    }

    private async Task customHitSound()
    {
        string folder = $"{OS.GetUserDataDir()}/smoke";
        Directory.CreateDirectory(folder);
        string wav = $"{folder}/beep.wav";
        File.WriteAllBytes(wav, testWav());

        string existing = CustomSounds.PathFor(CustomSounds.HIT);
        byte[] backup = existing == null ? null : File.ReadAllBytes(existing);

        try
        {
            check(CustomSounds.Set(CustomSounds.HIT, wav), "a wav file was refused");
            check(CustomSounds.PathFor(CustomSounds.HIT)?.EndsWith(".wav", StringComparison.Ordinal) == true, "the sound was not stored");
            check(SoundManager.HitSound.Stream is AudioStreamWav, "the hit sound is not the chosen file");

            string text = $"{folder}/notes.txt";
            File.WriteAllText(text, "not a sound");
            check(!CustomSounds.Set(CustomSounds.HIT, text), "a text file was accepted as a sound");

            CustomSounds.Reset(CustomSounds.HIT);
            check(CustomSounds.PathFor(CustomSounds.HIT) == null, "reset left the custom sound");
            check(SoundManager.HitSound.Stream is not AudioStreamWav, "reset did not go back to the skin's sound");
        }
        finally
        {
            if (backup != null)
            {
                File.WriteAllBytes(existing, backup);
                SkinManager.Load();
            }
        }

        await seconds(0.1);
    }

    /// <summary>
    /// A tenth of a second of 440 Hz as a 16-bit mono wav
    /// </summary>
    private static byte[] testWav()
    {
        const int rate = 22050;
        int samples = rate / 10;
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);

        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + samples * 2);
        writer.Write("WAVEfmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8.ToArray());
        writer.Write(samples * 2);

        for (int i = 0; i < samples; i++)
        {
            writer.Write((short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 8000));
        }

        return stream.ToArray();
    }

    private async Task clickableToast()
    {
        await openMenu("Home");

        // Toasts still sliding in when the scene changes must not hold up the ones after them
        for (int i = 0; i < 4; i++)
        {
            _ = ToastNotification.Notify("Smoke test toast before a song", 1, false, false);
        }

        await play(pickMap(), 1, [new AutoplayModifier()]);
        await leaveGame();
        check(
            !descendants<PanelContainer>(SceneManager.Scene)
                .Any(panel => panel.Name.ToString().StartsWith("NotificationToast_", StringComparison.Ordinal)),
            "toasts from before the song are still there"
        );

        bool clicked = false;
        _ = ToastNotification.Notify("Smoke test toast", 0, false, false, () => clicked = true);

        PanelContainer toast = descendants<PanelContainer>(SceneManager.Scene)
            .LastOrDefault(panel =>
                panel.Name.ToString().StartsWith("NotificationToast_", StringComparison.Ordinal) && panel.MouseFilter == Control.MouseFilterEnum.Stop
            );
        check(toast != null, "there is no clickable toast");

        // It slides in from the right, later if toasts of the tests before are still moving
        await seconds(1);
        await waitUntil(() => rectVisible(toast), 4, "clickable toast is not on screen");

        await click(toast);
        check(clicked, "clicking the toast did not run its action");
        await waitUntil(() => !IsInstanceValid(toast) || !rectVisible(toast), 3, "toast stayed after it was clicked");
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

            check(
                list.Maps.Count > 0 && list.Maps.All(map => map.Difficulty == difficulty),
                $"difficulty {difficulty} filter is wrong: {list.Maps.Count} maps listed"
            );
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

    private async Task settingsSearch()
    {
        SettingsMenu menu = SettingsMenu.Instance;
        LineEdit search = (LineEdit)menu.FindChild("Search", true, false);
        check(search != null, "settings search box missing");

        try
        {
            menu.ShowMenu(true);
            await seconds(0.4);
            check(rectVisible(search), "search box is not on screen");

            await pressKey(Key.F, ctrl: true);
            check(search.HasFocus(), "Ctrl+F did not focus the search box");

            search.Text = "volume";
            search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
            await frame();

            Control master = (Control)menu.FindChild("VolumeMaster", true, false);
            Control sensitivity = (Control)menu.FindChild("Sensitivity", true, false);
            check(master.IsVisibleInTree(), "matching setting (Master Volume) is not shown");
            check(!sensitivity.Visible, "non-matching setting (Sensitivity) is still shown");

            Button audio = descendants<Button>(menu.GetNode("Holder/Sidebar"))
                .First(button => button.Text.StartsWith("AUDIO", StringComparison.Ordinal));
            check(audio.Text.Contains("(", StringComparison.Ordinal), $"sidebar does not show match counts: {audio.Text}");

            search.Text = "";
            search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
            await frame();
            check(sensitivity.Visible, "clearing the search did not restore all settings");
            check(audio.Text == "AUDIO", $"sidebar label not restored: {audio.Text}");
        }
        finally
        {
            search.Text = "";
            search.EmitSignal(LineEdit.SignalName.TextChanged, "");
            search.ReleaseFocus();
            menu.HideMenu();
            await seconds(0.3);
        }
    }

    private async Task settingsRightClickReset()
    {
        var settings = SettingsManager.Instance.Settings;
        double original = settings.CameraParallax.Value;
        SettingsMenu menu = SettingsMenu.Instance;

        try
        {
            menu.ShowMenu(true);
            await seconds(0.4);
            menu.SelectCategory((ScrollContainer)menu.FindChildren("Gameplay", "ScrollContainer", true, false)[0]);
            await frame();

            settings.CameraParallax.Value = settings.CameraParallax.DefaultValue + 0.5;
            Label title = ((Control)menu.FindChild("CameraParallax", true, false)).GetNode<Label>("Title");

            await clickAt(title.GetGlobalRect().GetCenter(), MouseButton.Right);
            check(
                Math.Abs(settings.CameraParallax.Value - settings.CameraParallax.DefaultValue) < 0.0001,
                $"right-click left Camera Parallax at {settings.CameraParallax.Value}"
            );
        }
        finally
        {
            settings.CameraParallax.Value = original;
            menu.HideMenu();
            await seconds(0.3);
        }
    }

    private async Task menuShortcuts()
    {
        MainMenu menu = mainMenu();
        await openMenu("Home");

        await pressKey(Key.Key2, ctrl: true);
        await seconds(0.3);
        check(menu.CurrentMenu.Name == "Play", $"Ctrl+2 opened {menu.CurrentMenu.Name}");

        await pressKey(Key.Tab, ctrl: true);
        await seconds(0.3);
        check(menu.CurrentMenu.Name == "Browse", $"Ctrl+Tab opened {menu.CurrentMenu.Name}");

        await pressKey(Key.Tab, ctrl: true, shift: true);
        await seconds(0.3);
        check(menu.CurrentMenu.Name == "Play", $"Ctrl+Shift+Tab opened {menu.CurrentMenu.Name}");

        await pressKey(Key.Key1, ctrl: true);
        await seconds(0.3);
        check(menu.CurrentMenu.Name == "Home", $"Ctrl+1 opened {menu.CurrentMenu.Name}");

        await pressKey(Key.B, ctrl: true);
        check(menu.CurrentMenu.Name == "Browse", $"Ctrl+B opened {menu.CurrentMenu.Name}");
        await openMenu("Home");
    }

    private async Task statsPanel()
    {
        Panel extras = await openMenu("Extras");

        Label value(string row) => (Label)extras.FindChild(row, true, false).GetNode("Value");

        string totalScore = Stats.Instance.TotalScore.ToString(System.Globalization.CultureInfo.InvariantCulture);
        check(value("TotalScore").Text == totalScore, $"total score shows {value("TotalScore").Text}, expected {totalScore}");

        string playtime = value("TotalPlaytime").Text;
        check(System.Text.RegularExpressions.Regex.IsMatch(playtime, @"^\d+(h \d\dm|m|s)$"), $"total playtime shows {playtime}");
        check(value("FavouriteMap").Text.Length > 0, "favourite map is blank");

        await openMenu("Home");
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

    private async Task importLinksAndPacks()
    {
        const string name = "__smoke_link_import__";
        string folder = Path.Combine(Constants.USER_FOLDER, "cache", "smoke_link_import");
        string clipboard = DisplayServer.ClipboardGet();

        try
        {
            // Pasted links: Discord attachments are kept, anything else is skipped
            string pasted =
                "check this https://cdn.discordapp.com/attachments/1/2/a_map.sspm?ex=1&is=2&hm=3&\n"
                + "<https://media.discordapp.net/attachments/1/2/pack.zip?ex=1>\n"
                + "https://cdn.discordapp.com.evil.example/attachments/x.sspm http://cdn.discordapp.com/attachments/1/2/b.rhm "
                + "https://cdn.discordapp.com/attachments/1/2/a_map.sspm?ex=1&is=2&hm=3&";
            List<string> links = MapLinkImport.FindLinks(pasted);
            check(links.Count == 4, $"expected 4 distinct links, found {links.Count}");
            check(links.Count(MapLinkImport.IsAllowedLink) == 2, "only the two https Discord links should be allowed");
            check(links[1].EndsWith("?ex=1", StringComparison.Ordinal), $"angle bracket not trimmed from '{links[1]}'");

            // The Import button opens the popup with both ways to import
            await openMenu("Play");
            DisplayServer.ClipboardSet("");
            await click(findButton(mainMenu(), "Import"));
            await seconds(0.3);

            ImportPopup popup = GetTree().Root.GetChildren().OfType<ImportPopup>().FirstOrDefault();
            check(popup != null && popup.Visible, "import popup did not open");
            findButton(popup, "Choose Files...");

            TextEdit edit = descendants<TextEdit>(popup).First();
            edit.Text = pasted;
            edit.EmitSignal(TextEdit.SignalName.TextChanged);
            Button install = descendants<Button>(popup).First(button => button.Text.StartsWith("Download & Install", StringComparison.Ordinal));
            check(install.Text == "Download & Install (2)" && !install.Disabled, $"install button shows '{install.Text}'");
            check(
                descendants<Label>(popup).Any(label => label.Text.Contains("2 links are not Discord", StringComparison.Ordinal)),
                "skipped links are not mentioned"
            );
            // Set RHYTHIA_TEST_IMPORT_SHOT to a .png path to capture the popup
            if (System.Environment.GetEnvironmentVariable("RHYTHIA_TEST_IMPORT_SHOT") is { Length: > 0 } shotPath)
            {
                await seconds(0.3);
                GetViewport().GetTexture().GetImage().SavePng(shotPath);
            }

            popup.Hide();

            // A .zip pack with a map in a subfolder, a readme and macOS junk installs just the map
            string source = MapManager
                .Maps.FirstOrDefault(map => Directory.Exists(map.FolderPath) && File.Exists(Path.Combine(map.FolderPath, "objects.phxmo")))
                ?.FolderPath;
            check(source != null, "no installed map to build a test pack from");

            Directory.CreateDirectory(folder);
            string phxm = Path.Combine(folder, $"{name}.phxm");
            System.IO.Compression.ZipFile.CreateFromDirectory(source, phxm);

            string pack = Path.Combine(folder, "Smoke_Pack.zip");

            using (var archive = System.IO.Compression.ZipFile.Open(pack, System.IO.Compression.ZipArchiveMode.Create))
            {
                System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(archive, phxm, $"Smoke Pack/{name}.phxm");
                archive.CreateEntry("Smoke Pack/readme.txt");
                archive.CreateEntry($"__MACOSX/Smoke Pack/._{name}.phxm");
            }

            File.Delete(phxm);

            await MapLinkImport.ImportFiles([pack]);
            await waitUntil(() => MapManager.Maps.Any(map => map.Name == name), 10, "the map from the .zip pack was not installed");
            check(
                !Directory.Exists(Path.Combine(Constants.USER_FOLDER, "cache", "link_import"))
                    || Directory.GetDirectories(Path.Combine(Constants.USER_FOLDER, "cache", "link_import")).Length == 0,
                "the unpacked files were not cleaned up"
            );
        }
        finally
        {
            DisplayServer.ClipboardSet(clipboard);

            Map imported = MapManager.Maps.FirstOrDefault(map => map.Name == name);

            if (imported != null)
            {
                MapManager.Delete(imported);
                await seconds(0.5);
                SoundManager.UpdateJukeboxQueue();
            }

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            await openMenu("Home");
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
        int mapOffset = map.LocalOffset;
        int playCount = map.PlayCount;

        try
        {
            settings.PitchLock.Value = true;
            settings.PlayfieldOffsetX.Value = 1;
            map.LocalOffset = 7;
            MapManager.Update(map);

            await play(map, 1.5, [new AutoplayModifier()]);

            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Hits > 0, 30, "autoplay hit nothing");

            check(Game.Attempt.Misses == 0, $"autoplay missed {Game.Attempt.Misses} notes");
            check(Mathf.IsEqualApprox(runner.Camera.HOffset, -1f), $"playfield offset not applied (HOffset {runner.Camera.HOffset})");
            check(Game.Attempt.LibraryMap == map, "attempt is not linked to the library map");
            check(Game.Attempt.Map.LocalOffset == 7, $"saved per-map offset not used in game ({Game.Attempt.Map.LocalOffset})");
            check(Game.Attempt.AudioOffset == settings.LocalOffset.Value + 7, "audio offset ignores per-map offset");
            // autoplay runs are watched, not played, so they don't count towards the map's plays or the stats
            check(map.PlayCount == playCount, $"autoplay changed the play count from {playCount} to {map.PlayCount}");

            Map stored = DatabaseService.Connection.Find<Map>(map.Id);
            check(stored != null && stored.PlayCount == playCount, $"autoplay play count saved (database has {stored?.PlayCount})");

            int bus = AudioServer.GetBusIndex("Song");
            check(bus >= 0, "Song audio bus missing");
            check(AudioServer.IsBusEffectEnabled(bus, 0), "pitch lock effect not enabled at 1.5x");

            // The song plays a little faster or slower than 1.5x while it catches up with the notes, more so on slow computers
            var pitchShift = (AudioEffectPitchShift)AudioServer.GetBusEffect(bus, 0);
            check(Mathf.Abs(SoundManager.Song.PitchScale - 1.5f) < 0.51f, $"the song plays at {SoundManager.Song.PitchScale}x");
            await waitUntil(
                () => Mathf.Abs(pitchShift.PitchScale * SoundManager.Song.PitchScale - 1) < 0.02f,
                5,
                "pitch lock does not undo the song's speed"
            );

            check(descendants<ReplayAnalysisOverlay>(Game.Instance).All(overlay => !overlay.Visible), "replay overlay visible outside replays");
        }
        finally
        {
            settings.PitchLock.Value = pitchLock;
            settings.PlayfieldOffsetX.Value = offsetX;
            await leaveGame();

            map.LocalOffset = mapOffset;
            map.PlayCount = playCount;
            MapManager.Update(map);
        }
    }

    private Task scoreRules()
    {
        foreach (int notes in new[] { 1, 7, 399, 1000, 5321 })
        {
            ScoreCounter perfect = new(notes, Scoring.MultiplierIncrement(notes), 1.1);
            check(perfect.Grade() == "S+", $"the grade starts at {perfect.Grade()}");

            for (int i = 0; i < notes; i++)
            {
                perfect.Hit(HitTiming.Perfect);
                check(perfect.Grade() == "S+", $"a perfect run of {notes} notes is at {perfect.Grade()} after {i + 1}");
            }

            check(perfect.Score == 1_100_000, $"a perfect run of {notes} notes with a bonus of 1.1 gives {perfect.Score}");
            check(perfect.Accuracy == 100, $"a perfect run has {perfect.Accuracy}% accuracy");
        }

        check(new ScoreCounter(0, 2).Score == 0, "a map without notes breaks the score");

        // Hits are judged by the value a replay stores, so reading it back must give the same one
        for (int stored = 0; stored <= 254; stored++)
        {
            float lateness = stored / Scoring.REPLAY_TIMING_SCALE;
            check(Scoring.ReplayTiming(lateness) == stored, $"replay timing {stored} is read as {Scoring.ReplayTiming(lateness)}");
        }

        for (float lateness = -3; lateness < 60; lateness += 0.07f)
        {
            HitTiming live = Scoring.Judge(lateness);
            HitTiming replayed = Scoring.Judge(Scoring.ReplayTiming(lateness) / Scoring.REPLAY_TIMING_SCALE);
            check(live == replayed, $"a hit {lateness} ms late is {live}, but {replayed} in its replay");
        }

        check(Scoring.Judge(32) == HitTiming.Perfect && Scoring.Judge(33) == HitTiming.Great, "perfect hits do not end at 32 ms");
        check(Scoring.Judge(42) == HitTiming.Great && Scoring.Judge(43) == HitTiming.Okay, "great hits do not end at 42 ms");
        check(Scoring.Judge(53) == HitTiming.Okay && Scoring.Judge(54) == HitTiming.Bad, "okay hits do not end at 53 ms");

        ScoreCounter counter = new(1000, 5);

        for (int i = 0; i < 60; i++)
        {
            counter.Hit(HitTiming.Great);
        }

        check(counter.Multiplier == Scoring.MAX_MULTIPLIER && counter.Count(HitTiming.Great) == 60, "60 hits do not reach the highest multiplier");
        counter.Miss();
        check(counter.Multiplier == 3 && counter.Combo == 0, $"a miss leaves the multiplier at {counter.Multiplier}");
        counter.Miss();
        counter.Miss();
        counter.Miss();
        check(counter.Multiplier == 1 && counter.Misses == 4, $"four misses leave the multiplier at {counter.Multiplier}");
        counter.Reset();
        check(counter.Judged == 0 && counter.Score == 0 && counter.Multiplier == 1 && counter.Count(HitTiming.Great) == 0, "reset keeps something");

        foreach ((double share, string grade) in new[] { (0.95, "S"), (0.9, "A"), (0.8, "B"), (0.7, "C"), (0.6, "D"), (0.55, "F"), (0.3, "F") })
        {
            check(Scoring.Grade(1, share, true) == grade, $"{share:P0} of the score is graded {Scoring.Grade(1, share, true)}, not {grade}");
        }

        check(Scoring.Grade(0.97, 2, true) == "S" && Scoring.Grade(1, 0.9, false) == "A+", "the bonus or the plus is not graded right");

        return Task.CompletedTask;
    }

    /// <summary>
    /// A made-up play: how late each note was hit, -1 for a miss. Misses tend to come in groups, like real ones.
    /// </summary>
    private static float[] madeUpPlay(Random random, int notes, double missChance, double averageLateness)
    {
        float[] timings = new float[notes];
        bool missing = false;

        for (int i = 0; i < notes; i++)
        {
            missing = random.NextDouble() < (missing ? 0.45 : missChance);
            timings[i] = missing ? -1 : (int)Math.Clamp(averageLateness + (random.NextDouble() + random.NextDouble() - 1) * 30, 0, 55);
        }

        return timings;
    }

    /// <summary>
    /// The score a play got before the scoring changed
    /// </summary>
    private static ulong firstScoring(float[] timings, int notes, double bonus)
    {
        uint increment = Math.Max(2, (uint)notes / 200);
        uint multiplier = 1;
        uint progress = 0;
        uint score = 0;

        foreach (float timing in timings)
        {
            if (timing < 0)
            {
                multiplier = Math.Max(1, multiplier - 1);
                progress = 0;
                continue;
            }

            float factor = 1 - Math.Max(0, timing - 25) / 150f;
            score += (uint)(100 * multiplier * bonus * factor);

            if (++progress == increment && multiplier < 8)
            {
                progress = multiplier == 7 ? increment : 0;
                multiplier++;
            }
        }

        return score;
    }

    private static ScoreCounter currentScoring(float[] timings, int notes, double bonus)
    {
        ScoreCounter counter = new(notes, Scoring.MultiplierIncrement(notes), bonus);

        foreach (float timing in timings)
        {
            if (timing < 0)
            {
                counter.Miss();
            }
            else
            {
                counter.Hit(Scoring.Judge(timing));
            }
        }

        return counter;
    }

    private static Leaderboard.Score oldScore(string id, float[] timings, int notes, bool passed, double speed, params string[] modifiers)
    {
        double bonus = Rhythia.Modifiers.Where(mod => modifiers.Contains(mod.Name)).Aggregate(1.0, (all, mod) => all * mod.ScoreMultiplier);
        int hits = timings.Count(timing => timing >= 0);

        return new(
            id,
            "You",
            passed,
            firstScoring(timings, notes, bonus * Scoring.SpeedBonus(speed)),
            Math.Floor((float)hits / timings.Length * 10000) / 100,
            // December 6, 2026: modifiers have counted since the 4th
            1796515200,
            timings.Length * 100,
            notes * 100,
            speed,
            modifiers.ToDictionary(name => name, _ => true),
            ""
        )
        {
            ScoringVersion = 1,
        };
    }

    /// <summary>
    /// Writes a replay with only what its score needs
    /// </summary>
    private static void writeReplay(string path, float[] timings, int notes)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);

        writer.Write("phxr"u8);
        writer.Write((byte)2);
        writer.Write(new byte[5 * 8 + 2 + 4 * 8 + 1]);

        foreach (string text in new[] { "", "smoke" })
        {
            writer.Write((uint)text.Length);
            writer.Write(System.Text.Encoding.UTF8.GetBytes(text));
        }

        writer.Write((ulong)notes);
        writer.Write(3u);
        writer.Write("You"u8);
        writer.Write(2UL);
        writer.Write(new byte[2 * 12]);
        writer.Write(0UL);
        writer.Write((ulong)timings.Length);
        writer.Write([.. timings.Select(timing => timing < 0 ? (byte)255 : Scoring.ReplayTiming(timing))]);
        writer.Write(0UL);
        writer.Flush();
        writer.Write(System.Security.Cryptography.SHA256.HashData(stream.ToArray()));
        writer.Flush();
        File.WriteAllBytes(path, stream.ToArray());
    }

    private Task scoreConversion()
    {
        const string name = "smoke_test_scores";
        const int notes = 1200;
        string path = $"{Leaderboard.Folder}/{name}";
        string backup = $"{ScoreConverter.BackupFolder}/{name}";
        string replay = $"{Constants.USER_FOLDER}/replays/{name}_replay.phxr";
        int[] times = [.. Enumerable.Range(0, notes).Select(i => i * 100)];
        Random random = new(7);

        void cleanUp()
        {
            foreach (string file in new[] { path, $"{path}.tmp", $"{path}.corrupted", backup, replay }.Where(File.Exists))
            {
                File.Delete(file);
            }
        }

        cleanUp();

        try
        {
            float[] recorded = madeUpPlay(random, notes, 0.02, 24);
            float[] failed = madeUpPlay(random, notes / 3, 0.05, 20);

            Leaderboard old = new() { MapID = name, Path = path };
            old.Add(oldScore($"{name}_perfect", new float[notes], notes, true, 1));
            old.Add(oldScore($"{name}_fast", new float[notes], notes, true, 1.5, "Ghost", "Hardrock"));
            old.Add(oldScore($"{name}_replay", recorded, notes, true, 1.25, "Ghost"));
            old.Add(oldScore($"{name}_failed", failed, notes, false, 1));
            old.Save();
            writeReplay(replay, recorded, notes);
            byte[] original = File.ReadAllBytes(path);

            Leaderboard unknown = Leaderboard.Load(name, null);
            check(unknown.Scores.Count == 4, "scores got lost without the map");
            // The replay knows how many notes the map has, so that was enough. Start over without the replay.
            check(unknown.Scores.All(score => score.ScoringVersion == Scoring.VERSION), "the replay's note count was not used");
            File.WriteAllBytes(path, original);
            File.Delete(backup);
            File.Delete(replay);
            check(Leaderboard.Load(name, null).Scores.All(score => score.ScoringVersion == 1), "scores were converted without the map");
            check(File.ReadAllBytes(path).SequenceEqual(original), "the file changed without the map");
            writeReplay(replay, recorded, notes);

            Leaderboard converted = Leaderboard.Load(name, times);
            Leaderboard.Score get(string id) => converted.Scores.First(score => score.AttemptID == $"{name}_{id}");
            check(converted.Valid && converted.Scores.Count == 4, $"{converted.Scores.Count} of 4 scores are left");
            check(get("perfect").Value == 1_000_000 && get("perfect").Grade == "S+", $"the perfect score became {get("perfect").Value}");
            check(
                get("perfect").Estimated && get("perfect").OldValue == old.Scores.First(s => s.AttemptID == $"{name}_perfect").Value,
                "no old value"
            );

            double fastBonus = 1.03 * 1.08 * 1.2;
            check(Math.Abs(get("fast").Value - fastBonus * 1_000_000) < 1, $"the fast score became {get("fast").Value}");

            ScoreCounter exact = currentScoring(recorded, notes, 1.03 * Scoring.SpeedBonus(1.25));
            check(!get("replay").Estimated && get("replay").Value == exact.Score, $"the replay gives {get("replay").Value}, not {exact.Score}");
            check(get("replay").Grade == exact.Grade(), $"the replay is graded {get("replay").Grade}, not {exact.Grade()}");
            check(get("failed").Grade == "F" && get("failed").Value is > 0 and < 400_000, $"the failed score became {get("failed").Value}");
            check(converted.Scores.Zip(converted.Scores.Skip(1)).All(pair => pair.First.Value >= pair.Second.Value), "the scores are not sorted");
            check(File.ReadAllBytes(backup).SequenceEqual(original), "the original file was not kept");

            byte[] once = File.ReadAllBytes(path);
            Leaderboard again = Leaderboard.Load(name, times);
            check(File.ReadAllBytes(path).SequenceEqual(once), "scores were converted twice");
            check(
                again.Scores[0].OldValue == converted.Scores[0].OldValue && again.Scores[0].Grade == converted.Scores[0].Grade,
                "marks were not saved"
            );

            // An older version of the game saves the converted scores without their marks
            for (int i = 0; i < again.Scores.Count; i++)
            {
                again.Scores[i] = again.Scores[i] with { ScoringVersion = 1 };
            }

            again.Save();
            Leaderboard.Load(name, times);
            check(File.ReadAllBytes(path).SequenceEqual(once), "scores saved by an older version were converted from the wrong value");

            Leaderboard.AddScore(name, times, get("perfect") with { AttemptID = $"{name}_new", Value = 5, OldValue = 0 });
            check(Leaderboard.Load(name, times).Scores[^1].AttemptID == $"{name}_new", "a new score was not added");

            File.WriteAllBytes(path, once[..^5]);
            check(
                !Leaderboard.Load(name, times).Valid && File.ReadAllBytes($"{path}.corrupted").SequenceEqual(once[..^5]),
                "a broken file was not kept"
            );

            // From before modifiers counted, so the bonus is not in the old score. Converted by versions that did not know that
            Leaderboard.Score early = oldScore($"{name}_early", new float[notes], notes, true, 1) with
            {
                Time = 1000,
            };
            early.Modifiers = new() { ["Hardrock"] = true };
            cleanUp();
            Leaderboard earlier = new() { MapID = name, Path = path };
            earlier.Add(early);
            earlier.Add(early with { AttemptID = $"{name}_wrong", OldValue = early.Value, Value = 900_000, Estimated = true, ScoringVersion = 2 });
            earlier.Save();

            // The first load converts, the second finds nothing left to convert and looks at the estimates
            Leaderboard.Load(name, times);
            earlier = Leaderboard.Load(name, times);
            check(
                earlier.Scores.Count == 2 && earlier.Scores.All(score => score.Value == 1_080_000 && score.Grade == "S+"),
                $"scores from before modifiers counted became {string.Join(" and ", earlier.Scores.Select(score => score.Value))}"
            );

            // Estimates against what each play is really worth
            List<double> errors = [];

            for (int i = 0; i < 300; i++)
            {
                int count = random.Next(150, 4000);
                float[] play = madeUpPlay(random, count, random.NextDouble() * random.NextDouble() * 0.08, random.Next(5, 35));
                Leaderboard.Score score = oldScore("", play, count, true, 1);
                score.OldValue = score.Value;
                errors.Add(((double)ScoreConverter.Estimate(score, count, null).value - currentScoring(play, count, 1).Score) / 10000);
            }

            double average = errors.Average(Math.Abs);
            log(
                $"estimated scores are off by {average:F2}% of the full score on average ({errors.Average():+0.00;-0.00}%), {errors.Max(Math.Abs):F2}% at most"
            );
            check(average < 5 && Math.Abs(errors.Average()) < 4, $"estimated scores are off by {average:F2}% on average");
        }
        finally
        {
            cleanUp();
        }

        return Task.CompletedTask;
    }

    private async Task perfectResults()
    {
        Map map = pickMap();
        Note[] notes = map.Notes;
        int first = notes.Length - 12;

        originalPlayCounts.TryAdd(map, map.PlayCount);

        try
        {
            Game.StartQueued = false;
            Game.Play(map, 1, notes[first].Millisecond - 1, new CameraLock(), [new AutoplayModifier()]);
            await waitUntil(() => SceneManager.Scene is Game game && game.IsInsideTree() && game.Runner.Playing, 30, "game did not start");
            await waitUntil(() => Game.Attempt.Sum >= notes.Length - (int)Game.Attempt.FirstNote, 60, "the last notes were not judged");
            Game.Instance.Runner.Stop();
            await waitUntil(() => SceneManager.Scene is Results results && results.IsInsideTree(), 30, "no results");

            static string text(string node) => SceneManager.Scene.GetNode<Label>($"Holder/{node}").Text;
            check(Game.Attempt.Score == 1_000_000, $"the run gave {Game.Attempt.Score}");
            check(text("Score") == util.String.PadMagnitude(1_000_000), $"the results show a score of {text("Score")}");
            check(text("Grade") == "S+", $"the results show the grade {text("Grade")}");
            check(
                text("Timings/Perfect").EndsWith($" {Game.Attempt.Hits}", StringComparison.Ordinal),
                $"the results show '{text("Timings/Perfect")}'"
            );
            check(text("Timings/Missed").EndsWith(" 0", StringComparison.Ordinal), $"the results show '{text("Timings/Missed")}'");
        }
        finally
        {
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

    #region Gameplay recording

    /// <summary>
    /// Started with <c>--write-movie frames/f.png --fixed-fps 30 -- --record-gameplay[=title]</c>: plays a map on autoplay
    /// and logs the frame range of the gameplay so the movie frames can be trimmed into a GIF or video.
    /// Without a title it picks a map with a lively note density.
    /// </summary>
    private async Task recordGameplay(string argument)
    {
        int separator = argument.IndexOf('=', StringComparison.Ordinal);
        string query = separator > 0 ? argument[(separator + 1)..] : null;
        const double seconds_recorded = 12;

        try
        {
            await bootReachesMainMenu();

            Map map =
                (
                    query != null
                        ? MapManager.Maps.FirstOrDefault(map =>
                            !map.Ephemeral && $"{map.Artist} - {map.Title}".Contains(query, StringComparison.OrdinalIgnoreCase)
                        )
                        : MapManager
                            .Maps.Where(map => !map.Ephemeral && map.Length > 40000 && map.Notes.Length > 50)
                            .OrderBy(map => Math.Abs(map.Notes.Length / (map.Length / 1000.0) - 5))
                            .FirstOrDefault()
                ) ?? throw new SkipException($"no map matches '{query}'");
            log($"RECORD map={map.Artist} - {map.Title}");

            await play(map, 1, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing && Game.Attempt.Progress > map.Notes[0].Millisecond, 30, "game did not start");

            log($"RECORD start frame={Engine.GetFramesDrawn()}");
            await seconds(seconds_recorded);
            log($"RECORD end frame={Engine.GetFramesDrawn()}");
        }
        catch (Exception exception)
        {
            log($"FAIL  record: {exception.Message}");
        }
        finally
        {
            await leaveGame();
        }

        cleanup();
        GetTree().Quit(0);
    }

    /// <summary>
    /// Walks through the main Rhythia Plus features for a showcase video, recorded by OBS (or <c>--write-movie</c>).
    /// Started with <c>-- --record-tour</c>; moves the real mouse, so leave it alone while it runs. Logs when each part
    /// starts and ends (RECORD part=name start=unix ms, frame) so the loading in between can be cut out.
    /// </summary>
    private async Task recordTour(string argument)
    {
        int separator = argument.IndexOf('=', StringComparison.Ordinal);
        string query = separator > 0 ? argument[(separator + 1)..] : null;
        string clipboard = DisplayServer.ClipboardGet();
        SettingsProfile profile = SettingsManager.Instance.Settings;
        double fov = profile.FoV.Value;
        double approachRate = profile.ApproachRate.Value;
        bool displayFps = profile.DisplayFPS.Value;
        double[] volumes = [profile.VolumeMaster.Value, profile.VolumeMusic.Value, profile.VolumeMenuMusic.Value];
        string part = null;

        string stamp() => $"{(long)(Time.GetUnixTimeFromSystem() * 1000)} frame={Engine.GetFramesDrawn()}";

        void begin(string name)
        {
            part = name;
            log($"RECORD part={name} start={stamp()}");
        }

        void end() => log($"RECORD part={part} end={stamp()}");

        // Eases the real mouse to a point, so the cursor shows in a screen recording
        async Task glide(Vector2 target, double time = 0.45)
        {
            Vector2 from = GetViewport().GetMousePosition();
            ulong start = Time.GetTicksMsec();
            double t = 0;

            while (t < 1)
            {
                t = Math.Min(1, (Time.GetTicksMsec() - start) / 1000.0 / time);
                double eased = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
                Vector2 position = from.Lerp(target, (float)eased);
                Input.WarpMouse(position);
                GetViewport().PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position }, true);
                await frame();
            }
        }

        Vector2 center(Control control) => control.GetGlobalTransformWithCanvas() * (control.Size / 2);

        async Task glideClick(Control control)
        {
            await glide(center(control));
            await seconds(0.15);
            await click(control);
        }

        async Task openTab(string name)
        {
            await glide(center(mainMenu().TopBar.GetNode<Button>($"MenuButtons/{name}")));
            await seconds(0.1);
            await openMenu(name);
        }

        async Task animate(double time, Action<double> step)
        {
            ulong start = Time.GetTicksMsec();
            double t = 0;

            while (t < 1)
            {
                t = Math.Min(1, (Time.GetTicksMsec() - start) / 1000.0 / time);
                step(t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2);
                await frame();
            }
        }

        try
        {
            await bootReachesMainMenu();
            profile.DisplayFPS.Value = false;
            profile.VolumeMaster.Value = 100;
            profile.VolumeMusic.Value = 70;
            profile.VolumeMenuMusic.Value = 70;

            Map gameplay =
                (
                    query != null
                        ? MapManager.Maps.FirstOrDefault(map =>
                            !map.Ephemeral && $"{map.Artist} - {map.Title}".Contains(query, StringComparison.OrdinalIgnoreCase)
                        )
                        : MapManager
                            .Maps.Where(map => !map.Ephemeral && map.Length > 40000 && map.Notes.Length > 50 && map.Cover != Map.DefaultCover)
                            .OrderBy(map => Math.Abs(map.Notes.Length / (map.Length / 1000.0) - 5))
                            .FirstOrDefault()
                ) ?? throw new SkipException($"no installed map matches '{query}'");

            Vector2 screen = GetViewport().GetVisibleRect().Size;

            // Home: the now-playing card with the song cover
            await openMenu("Home");
            Input.WarpMouse(screen / 2);
            await seconds(1);
            begin("home");
            SoundManager.PlayJukebox(gameplay, false);
            await seconds(1.5);
            await glide(center(NowPlayingPopup.Instance) + new Vector2(0, 60), 0.8);
            await seconds(1.5);
            end();

            // Browse: pick a map and its preview plays
            await openTab("Browse");
            Panel browse = mainMenu().CurrentMenu;
            await click(findButton(browse, "Maps"));
            Container results = (Container)descendants<ScrollContainer>(browse).First().GetChild(0);
            await waitUntil(() => results.GetChildren().OfType<PanelContainer>().Count() > 3, 30, "no map rows appeared");
            await seconds(1);
            begin("browse");
            await seconds(0.5);
            PanelContainer pick = results.GetChildren().OfType<PanelContainer>().ElementAt(1);

            if (query != null)
            {
                // Search rhythia.com for the same song, typed like a player would
                LineEdit search = descendants<LineEdit>(browse).First(edit => edit.PlaceholderText.StartsWith("Search", StringComparison.Ordinal));
                await glideClick(search);
                string title = gameplay.Title;

                foreach (char letter in title)
                {
                    search.Text += letter;
                    search.CaretColumn = search.Text.Length;
                    search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
                    await seconds(0.06);
                }

                string word = title.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                await waitUntil(
                    () =>
                        results.GetChildren().OfType<PanelContainer>().FirstOrDefault() is { } first
                        && descendants<Label>(first).Any(label => label.Text.Contains(word, StringComparison.OrdinalIgnoreCase)),
                    30,
                    $"search for '{title}' found nothing"
                );
                await seconds(0.6);
                pick = results.GetChildren().OfType<PanelContainer>().First();
            }

            await glideClick(pick);
            await waitUntil(() => SoundManager.PreviewPlaying, 60, "preview never started playing");
            await seconds(1.5);
            await glide(center(descendants<Button>(browse).First(button => button.Name == "Download")), 0.7);
            await seconds(2.5);
            end();

            // Import: Discord links on the clipboard are already filled in
            DisplayServer.ClipboardSet(
                "https://cdn.discordapp.com/attachments/1/2/Lost_Woods.sspm\nhttps://cdn.discordapp.com/attachments/1/3/Weekly_Map_Pack.zip"
            );
            await openTab("Play");
            await seconds(0.6);
            begin("import");
            await seconds(0.4);
            await glideClick(findButton(mainMenu(), "Import"));
            await seconds(0.5);
            ImportPopup popup = GetTree().Root.GetChildren().OfType<ImportPopup>().FirstOrDefault();

            if (popup != null)
            {
                Button install = descendants<Button>(popup).First(button => button.Text.StartsWith("Download & Install", StringComparison.Ordinal));
                await glide(popup.Position + (Vector2)popup.Size / 2, 0.6);
                await glide(install.GetGlobalTransformWithCanvas() * (install.Size / 2) + popup.Position, 0.6);
            }

            await seconds(2);
            end();
            popup?.Hide();
            DisplayServer.ClipboardSet(clipboard);

            // Settings: the preview plays and follows the settings as they change
            await glide(center(findButton(mainMenu(), "Settings")));
            await seconds(0.15);
            SettingsMenu settings = SettingsMenu.Instance;
            settings.ShowMenu(true);
            await seconds(0.6);

            if (!settings.WasSkinPreviewToggled)
            {
                settings.ToggleSkinPreview();
            }

            await seconds(1);
            begin("settings");
            await glide(screen * new Vector2(0.75f, 0.45f), 0.8);
            await seconds(0.6);
            await animate(1.6, t => profile.FoV.Value = Mathf.Lerp(fov, 100, t));
            await seconds(0.5);
            await animate(
                1.6,
                t =>
                {
                    profile.FoV.Value = Mathf.Lerp(100, fov, t);
                    profile.ApproachRate.Value = Mathf.Lerp(approachRate, approachRate * 0.5, t);
                }
            );
            await seconds(1.5);
            end();
            profile.FoV.Value = fov;
            profile.ApproachRate.Value = approachRate;
            settings.ToggleSkinPreview();
            settings.HideMenu();
            await seconds(0.4);

            // Gameplay
            Input.WarpMouse(screen / 2);
            await play(gameplay, 1, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing && Game.Attempt.Progress > gameplay.Notes[0].Millisecond, 30, "game did not start");
            begin("gameplay");
            await seconds(12);
            end();
        }
        catch (Exception exception)
        {
            log($"FAIL  record: {exception.Message}");
        }
        finally
        {
            DisplayServer.ClipboardSet(clipboard);
            profile.FoV.Value = fov;
            profile.ApproachRate.Value = approachRate;
            profile.DisplayFPS.Value = displayFps;
            profile.VolumeMaster.Value = volumes[0];
            profile.VolumeMusic.Value = volumes[1];
            profile.VolumeMenuMusic.Value = volumes[2];

            if (Game.Instance != null)
            {
                await leaveGame();
            }
        }

        cleanup();
        GetTree().Quit(0);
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

        // Test runs count as plays; remember the real play count so cleanup() can put it back
        originalPlayCounts.TryAdd(map, map.PlayCount);

        Game.StartQueued = false;
        Game.Play(map, speed, startFrom, new CameraLock(), mods);

        await waitUntil(() => SceneManager.Scene is Game game && game.IsInsideTree() && game.Runner != null, 30, "game scene did not load");
    }

    private readonly Dictionary<Map, int> originalPlayCounts = [];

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

        foreach ((Map map, int playCount) in originalPlayCounts)
        {
            map.PlayCount = playCount;
            MapManager.Update(map);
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

        // Right after the control under the mouse changes (a button turning into "Installed"), Godot takes the first
        // pushed move as leaving that control at the old place, so the move is sent again before the click counts as
        // blocked
        Control hovered = null;

        for (int attempt = 0; attempt < 3; attempt++)
        {
            await moveMouse(position);
            hovered = GetViewport().GuiGetHoveredControl();

            if (hovered == control || (hovered != null && control.IsAncestorOf(hovered)))
            {
                break;
            }
        }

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

    private async Task clickAt(Vector2 position, MouseButton buttonIndex = MouseButton.Left)
    {
        await moveMouse(position);

        foreach (bool pressed in new[] { true, false })
        {
            var mouseEvent = new InputEventMouseButton
            {
                Position = position,
                GlobalPosition = position,
                ButtonIndex = buttonIndex,
                ButtonMask = pressed ? (buttonIndex == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left) : 0,
                Pressed = pressed,
            };

            GetViewport().PushInput(mouseEvent, true);
            await frame();
        }

        await frame();
    }

    private async Task pressKey(Key key, bool ctrl = false, bool shift = false)
    {
        foreach (bool pressed in new[] { true, false })
        {
            var keyEvent = new InputEventKey
            {
                Keycode = key,
                PhysicalKeycode = key,
                Pressed = pressed,
                CtrlPressed = ctrl,
                MetaPressed = ctrl && OS.GetName() == "macOS", // shortcuts use Command there
                ShiftPressed = shift,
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
