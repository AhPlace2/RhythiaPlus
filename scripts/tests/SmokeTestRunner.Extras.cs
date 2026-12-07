using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Tests of the options and menus suggested by the community
/// </summary>
public partial class SmokeTestRunner
{
    private void addExtraTests()
    {
        tests.Add(("A map's difficulty, BPM, tags and cover can be edited and are found by the search", mapEditing));
        tests.Add(("Right-clicking a map opens its menu, and holding the button still scrolls", mapContextMenu));
        tests.Add(("The wide grid covers the menu and gives the space back", wideGrid));
        tests.Add(("Sorting by Note Count goes from few to many notes", sortByNoteCount));
        tests.Add(("Map info shows length and BPM at the chosen speed, and the attempts", mapInfoTimes));
        tests.Add(("Bookmarks are added in a song, shown on the slider, started from and removed", bookmarks));
        tests.Add(("Importing several maps counts them on a progress bar", importProgress));
        tests.Add(("BPM and snaps are worked out from the notes", mapTiming));
        tests.Add(("A map's approach speeds survive its file and are followed", approachSpeeds));
        tests.Add(("No Fail counts every death and goes on", noFailDeaths));
        tests.Add(("Perfection fails a run that can't reach the accuracy any more", perfectionFails));
        tests.Add(("Click needs a click for every note", clickModifier));
        tests.Add(("Reverse plays the positions back to front", reverseModifier));
        tests.Add(("Resuming counts down first", unpauseCountdown));
        tests.Add(("Holding a scroll key changes sensitivity and approach in a song", scrollKeys));
        tests.Add(("Every note look, hit animation and cursor option runs in a song", noteLooks));
        tests.Add(("Another menu font is used and the old one comes back", menuFont));
        tests.Add(("Song pitch, render resolution and space speed are applied", appOptions));
    }

    private static Map findMap(string name) => MapManager.Maps.Find(map => map.Name == name);

    /// <summary>
    /// Adds a map to the library for the time of a test
    /// </summary>
    private static async Task withMap(string name, Func<Map, Task> test)
    {
        string folder = $"{MapUtil.MapsFolder}/{name}";
        writeMapFolder(folder, name);

        try
        {
            MapCache.Load(true);
            MapList.Instance.UpdateMaps();
            await test(findMap(name) ?? throw new InvalidOperationException("the test map was not added"));
        }
        finally
        {
            MapList.Instance.Search("", "");
            Directory.Delete(folder, true);
            MapCache.Load(true);
            MapList.Instance.UpdateMaps();

            if (MapManager.Maps.Count > 0)
            {
                MapList.Instance.Select(MapManager.Maps[0], false, false);
            }
        }
    }

    /// <summary>
    /// Screenshots of what opens from the map list
    /// </summary>
    private async Task captureMapMenus(Func<string, Task> shot)
    {
        MapList list = MapList.Instance;
        MapList.ListLayout layout = list.Layout;
        Map map = MapInfo.Instance.Map;
        string bookmarks = map.Bookmarks;

        map.Bookmarks = $"{map.Length / 3},{map.Length * 2 / 3}";
        MapInfo.Instance.InfoContainer.UpdateInfo();
        await shot("play-bookmarks");
        map.Bookmarks = bookmarks;
        MapInfo.Instance.InfoContainer.UpdateInfo();

        MapContextMenu menu = list.OpenContextMenu(map, list.GetGlobalRect().GetCenter());
        await shot("play-menu");
        menu.Hide();

        MapEditPopup edit = MapEditPopup.Open(map);
        await shot("play-edit");
        edit.Hide();

        ImportProgress.Start(40);

        for (int i = 0; i < 14; i++)
        {
            ImportProgress.Step();
        }

        await shot("import-progress");
        ImportProgress.Finish();

        list.UpdateLayout(MapList.ListLayout.WideGrid);
        await seconds(1);
        await shot("play-wide-grid");
        list.UpdateLayout(layout);
    }

    private async Task mapEditing()
    {
        await openMenu("Play");
        await withMap(
            "smoke-edit",
            async map =>
            {
                string image = Path.Combine(Path.GetTempPath(), "smoke-cover.png");
                using Image red = Image.CreateEmpty(1500, 750, false, Image.Format.Rgb8);
                red.Fill(Colors.Red);
                red.SavePng(image);
                map.Favorite = true;

                MapList.Instance.Select(map, false);
                MapEditPopup popup = MapEditPopup.Open(map);
                await frame();
                check(popup.Visible, "the edit popup did not open");

                descendants<LineEdit>(popup).First(edit => edit.Name == "Bpm").Text = "abc";
                popup.Save();
                check(popup.Visible && map.Bpm == 0, "a BPM that is no number was accepted");

                OptionButton difficulty = descendants<OptionButton>(popup).First(button => button.Name == "Difficulty");
                difficulty.Select(4);
                difficulty.EmitSignal(OptionButton.SignalName.ItemSelected, 4);
                descendants<LineEdit>(popup).First(edit => edit.Name == "DifficultyName").Text = "Mäh \"4\"";
                descendants<LineEdit>(popup).First(edit => edit.Name == "Bpm").Text = "174,5";
                descendants<LineEdit>(popup).First(edit => edit.Name == "Tags").Text = " smoketag , , Jumps, jumps";
                popup.ChooseCover(image);
                popup.Save();
                await seconds(0.5);
                File.Delete(image);

                check(!popup.Visible, "the popup stayed open after saving");

                static void verify(Map saved, string where)
                {
                    check(
                        saved.Difficulty == 4 && saved.DifficultyName == "Mäh \"4\"",
                        $"{where}: difficulty {saved.Difficulty} {saved.DifficultyName}"
                    );
                    check(saved.Bpm == 174.5, $"{where}: BPM {saved.Bpm}");
                    check(saved.Tags == "smoketag, Jumps", $"{where}: tags '{saved.Tags}'");
                }

                verify(map, "map");
                verify(MapCache.FetchAll().Find(each => each.Name == map.Name), "database");
                Map decoded = MapParser.Decode(map.FolderPath, null, false, false);
                verify(decoded, "files");
                check(decoded.Title == map.Title && decoded.Notes.Length == map.Notes.Length, "editing changed other details");
                check(map.Cover.GetWidth() == MapEditor.MAX_COVER_SIDE, $"the cover is {map.Cover.GetWidth()} wide");
                check(MapInfo.Instance.InfoContainer.Map == map, "the map is not shown");
                check(
                    descendants<Label>(MapInfo.Instance.InfoContainer).Any(label => label.Text == "Mäh \"4\""),
                    "the map info still shows the old difficulty"
                );

                string hash = map.MetadataObjectHash;
                MapCache.Load(true);
                check(findMap(map.Name) == map && map.Favorite && map.MetadataObjectHash == hash, "the edited map was taken for another one");

                MapList.Instance.Search("SMOKETAG", "");
                check(MapList.Instance.Maps.Count == 1 && MapList.Instance.Maps[0] == map, $"the tag finds {MapList.Instance.Maps.Count} maps");
            }
        );
    }

    private async Task mapContextMenu()
    {
        await openMenu("Play");
        MapList list = MapList.Instance;
        await seconds(0.5);

        MapButton button = descendants<MapButton>(list).First(button => list.GetGlobalRect().Encloses(button.GetGlobalRect()));
        Map map = button.Map;
        bool favorite = map.Favorite;
        await clickAt(button.GetGlobalRect().GetCenter(), MouseButton.Right);

        MapContextMenu menu = list.GetNode<MapContextMenu>("MapContextMenu");
        check(menu.Visible && menu.Map == map, $"a right click on {map.Name} opened no menu");
        check(!list.MouseScroll, "the list still scrolls to the mouse");

        try
        {
            menu.Run(MapContextMenu.Entry.Favorite);
            check(map.Favorite == !favorite, "the menu did not change the favorite");
        }
        finally
        {
            menu.Hide();
            map.Favorite = favorite;
            MapManager.Update(map);
        }

        await seconds(0.3);
        Vector2 position = list.GetGlobalRect().GetCenter();

        void right(bool pressed) =>
            GetViewport()
                .PushInput(
                    new InputEventMouseButton
                    {
                        Position = position,
                        GlobalPosition = position,
                        ButtonIndex = MouseButton.Right,
                        ButtonMask = pressed ? MouseButtonMask.Right : 0,
                        Pressed = pressed,
                    },
                    true
                );

        right(true);
        await seconds(0.4);
        bool scrolled = list.MouseScroll;
        right(false);
        await frame();
        check(scrolled, "holding the right button no longer scrolls");
        check(!list.MouseScroll && !menu.Visible, "letting go after scrolling opened the menu");

        // Deleting asks first
        await withMap(
            "smoke-menu-delete",
            async map =>
            {
                list.OpenContextMenu(map, position).Run(MapContextMenu.Entry.Delete);
                await seconds(0.3);
                menu.Hide();
                OptionPopup popup = SceneManager.Root.GetChildren().OfType<OptionPopup>().Last(popup => popup.Shown);
                check(Directory.Exists(map.FolderPath), "the map was deleted without asking");
                popup.Options["Cancel"].EmitSignal(BaseButton.SignalName.Pressed);
                await seconds(0.3);
                check(Directory.Exists(map.FolderPath) && !popup.Shown, "Cancel did not keep the map");
            }
        );
    }

    private async Task wideGrid()
    {
        Panel play = await openMenu("Play");
        MapList list = MapList.Instance;
        MapList.ListLayout layout = list.Layout;
        float width = list.Size.X;

        try
        {
            list.UpdateLayout(MapList.ListLayout.WideGrid);
            await seconds(0.5);
            check(list.Size.X > play.Size.X * 0.85f, $"the wide grid is {list.Size.X} of {play.Size.X}");
            check(!MapInfo.Instance.Visible, "the map info is still there");

            MapButton[] row = [.. descendants<MapButton>(list).Where(button => button.Container == descendants<MapButton>(list).First().Container)];
            check(row.Length > 4 || MapManager.Maps.Count <= row.Length, $"a row has {row.Length} maps");

            MapContextMenu menu = list.OpenContextMenu(list.Maps[0], list.GlobalPosition);
            menu.Run(MapContextMenu.Entry.ShowDetails);
            menu.Hide();
            await seconds(0.5);
            check(list.Layout == MapList.ListLayout.Grid && MapInfo.Instance.Visible, "Show Details did not bring the map info back");
            check(Math.Abs(list.Size.X - width) < 1, $"the list was {width} wide and is {list.Size.X}");
        }
        finally
        {
            list.UpdateLayout(layout);
        }
    }

    private async Task sortByNoteCount()
    {
        Panel play = await openMenu("Play");
        MapList list = MapList.Instance;
        (MapList.SortType sort, bool ascending) = (list.Sorting.Value, list.Ascending.Value);

        try
        {
            await click(play.GetNode<Button>("SubTopBar/HBoxContainer/Sort"));
            await click(findButton(play, "Note Count"));
            int[] counts = [.. list.Maps.Where(map => !map.Favorite).Select(map => map.NoteCount)];

            check(list.Sorting.Value == MapList.SortType.NoteCount, "the button did not change the sort");
            check(counts.Length < 2 || counts.SequenceEqual(counts.Order()), "the maps are not in order");
            check(list.Maps.Take(20).All(map => map.NoteCount == map.Notes.Length), "a saved note count is wrong");
        }
        finally
        {
            list.Sorting.Value = sort;
            list.Ascending.Value = ascending;
            play.GetNode<Button>("SubTopBar/HBoxContainer/Sort").ButtonPressed = false;
        }
    }

    private async Task mapInfoTimes()
    {
        await openMenu("Play");
        double speed = Lobby.Speed;

        await withMap(
            "smoke-times",
            async map =>
            {
                (map.Length, map.Bpm, map.PlayCount) = (120000, 100, 3);
                MapList.Instance.Select(map, false);
                await frame();
                Label[] lines = [.. descendants<Label>(MapInfo.Instance.InfoContainer).Where(label => label.GetParent().Name == "Extra")];

                try
                {
                    Lobby.SetSpeed(1);
                    check(lines[0].Text == "2:00 · 100 BPM", $"at normal speed it says '{lines[0].Text}'");
                    check(lines[1].Text.EndsWith("3 attempts", StringComparison.Ordinal), $"the attempts are '{lines[1].Text}'");
                    Lobby.SetSpeed(1.5);
                    check(lines[0].Text == "1:20 · 150 BPM", $"at 1.5x it says '{lines[0].Text}'");
                }
                finally
                {
                    Lobby.SetSpeed(speed);
                }
            }
        );
    }

    private async Task bookmarks()
    {
        Map map = pickMap();
        string before = map.Bookmarks;

        try
        {
            map.Bookmarks = "";
            await play(map, 1, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing && Game.Attempt.Progress > 1000, 30, "game did not start");
            await pressKey(Key.B);
            check(map.GetBookmarks().Count == 1, $"the key added {map.GetBookmarks().Count} bookmarks");
            await pressKey(Key.B);
            check(map.GetBookmarks().Count == 1, "a second bookmark was added at the same place");
            await leaveGame();
            check(MapCache.FetchAll().Find(each => each.Id == map.Id).Bookmarks == map.Bookmarks, "the bookmark was not saved");

            await openMenu("Play");
            MapList.Instance.Select(map, false);
            await seconds(1);
            BookmarkBar bar = descendants<BookmarkBar>(MapInfo.Instance.InfoContainer).First();
            int time = map.Length / 2;
            map.Bookmarks = time.ToString(System.Globalization.CultureInfo.InvariantCulture);
            bar.Show(map);
            await frame();

            Vector2 at(int time) => bar.GetGlobalTransformWithCanvas() * new Vector2(bar.TimeToX(time), bar.Size.Y / 2);

            await clickAt(at(time));
            check(Math.Abs(Lobby.StartFrom - time) < 2, $"the click on {time} set the start to {Lobby.StartFrom}");
            await clickAt(at(time), MouseButton.Right);
            check(map.GetBookmarks().Count == 0, "a right click did not remove the bookmark");
            await clickAt(at(map.Length / 4), MouseButton.Right);
            check(
                map.GetBookmarks() is [int added] && Math.Abs(added - map.Length / 4) < map.Length / 50,
                $"a right click added '{map.Bookmarks}' for {map.Length / 4}"
            );
        }
        finally
        {
            Lobby.SetStartFrom(0);
            map.Bookmarks = before;
            MapCache.UpdateMap(map);
            await leaveGame();
        }
    }

    private async Task importProgress()
    {
        ImportProgress progress = MapParser.Instance.GetChildren().OfType<ImportProgress>().First();
        check(!progress.Visible, "the progress bar is there without an import");

        ImportProgress.Start(3);

        try
        {
            ImportProgress.Step();
            await frame();
            await frame();
            Godot.ProgressBar bar = descendants<Godot.ProgressBar>(progress).First();
            check(progress.Visible && bar.Value == 1 && bar.MaxValue == 3, $"the bar shows {bar.Value} of {bar.MaxValue}");
            check(
                descendants<Label>(progress).First().GetViewportRect().Encloses(descendants<PanelContainer>(progress).First().GetGlobalRect()),
                $"the bar is off screen, at {descendants<PanelContainer>(progress).First().GetGlobalRect()}"
            );
        }
        finally
        {
            ImportProgress.Finish();
        }

        await frame();
        await frame();
        check(!progress.Visible, "the progress bar stayed after the import");
    }

    private static Note[] beatNotes(double bpm, params double[] beats) =>
        [.. beats.Select((beat, index) => new Note(index, (int)Math.Round(1000 + beat * 60000 / bpm), index % 3 - 1, 0))];

    private Task mapTiming()
    {
        foreach (double bpm in new[] { 120.0, 128, 174, 95 })
        {
            List<double> beats = [];

            for (int i = 0; i < 64; i++)
            {
                beats.Add(i);

                if (i % 4 == 1)
                {
                    beats.Add(i + 0.5);
                }
                else if (i % 4 == 3)
                {
                    beats.AddRange([i + 0.25, i + 0.5, i + 0.75]);
                }
            }

            Note[] notes = beatNotes(bpm, [.. beats]);
            double estimate = MapTiming.EstimateBpm(notes);
            check(Math.Abs(estimate - bpm) < 1, $"{bpm} BPM was taken for {estimate}");

            MapTiming.FindSnaps(notes, bpm);

            for (int i = 0; i < notes.Length; i++)
            {
                int expected =
                    beats[i] % 1 == 0 ? 1
                    : beats[i] % 0.5 == 0 ? 2
                    : 4;
                check(notes[i].Snap == expected, $"beat {beats[i]} at {bpm} BPM is 1/{notes[i].Snap}");
            }
        }

        check(MapTiming.EstimateBpm(beatNotes(120, 0, 1, 2)) == 0, "three notes are enough for a BPM");

        return Task.CompletedTask;
    }

    private async Task approachSpeeds()
    {
        var settings = SettingsManager.Instance.Settings;
        bool setting = settings.MapApproachSpeeds.Value;

        await withMap(
            "smoke-approach",
            async map =>
            {
                string path = $"{map.FolderPath}/metadata.json";
                string text = File.ReadAllText(path).TrimEnd();
                File.WriteAllText(
                    path,
                    $"{text[..text.LastIndexOf('}')].TrimEnd()}, \"ApproachSpeeds\": [[0, 2], [\"x\", 1], [500, 0.01], [700]] }}"
                );

                Map decoded = MapParser.Decode(map.FolderPath, null, false, false);
                check(decoded.ApproachSpeeds.Length == 2, $"{decoded.ApproachSpeeds.Length} speeds were read");
                check(decoded.ApproachSpeeds[1].Speed == 0.25f, $"0.01 became {decoded.ApproachSpeeds[1].Speed}");
                check(decoded.EncodeMeta().Contains("\"ApproachSpeeds\""), "the speeds are not written");

                MapTiming.ApplyApproachSpeeds(decoded);
                check(
                    decoded.Notes.All(note => note.ApproachSpeed == (note.Millisecond >= 500 ? 0.25f : 2)),
                    $"the notes have {string.Join(", ", decoded.Notes.Select(note => note.ApproachSpeed))}"
                );
                await frame();
            }
        );

        settings.MapApproachSpeeds.Value = setting;
    }

    private async Task noFailDeaths()
    {
        var settings = SettingsManager.Instance.Settings;
        bool autoRestart = settings.AutoRestartOnDeath.Value;

        try
        {
            settings.AutoRestartOnDeath.Value = false;
            await play(pickMap(), 2, [new NoFailModifier()]);
            Input.WarpMouse(Vector2.Zero);
            await waitUntil(() => Game.Attempt.Deaths.Count >= 2 || Game.Attempt.Stopped, 90, "No Fail counted no two deaths");

            Attempt attempt = Game.Attempt;
            check(attempt.Deaths.Count >= 2, $"only {attempt.Deaths.Count} deaths in {attempt.Misses} misses");
            check(!attempt.Stopped, "No Fail ended the run");
            check(attempt.Deaths.Count * 4 <= attempt.Misses, $"{attempt.Deaths.Count} deaths in {attempt.Misses} misses");
        }
        finally
        {
            settings.AutoRestartOnDeath.Value = autoRestart;
            await leaveGame();
        }
    }

    private async Task perfectionFails()
    {
        var settings = SettingsManager.Instance.Settings;
        bool autoRestart = settings.AutoRestartOnDeath.Value;
        double accuracy = settings.PerfectionAccuracy.Value;

        try
        {
            settings.AutoRestartOnDeath.Value = false;
            settings.PerfectionAccuracy.Value = 100;
            await play(pickMap(), 1, [new PerfectionModifier()]);
            await waitUntil(() => Game.Attempt.Misses > 0, 30, "no note was missed");
            await waitUntil(() => !Game.Attempt.Alive, 5, "a miss did not fail a run for 100%");
            check(Game.Attempt.Misses == 1, $"the run went on for {Game.Attempt.Misses} misses");
        }
        finally
        {
            settings.AutoRestartOnDeath.Value = autoRestart;
            settings.PerfectionAccuracy.Value = accuracy;
            await leaveGame();
        }
    }

    /// <summary>
    /// Keeps the cursor on the next note without Autoplay's own hits
    /// </summary>
    private static void aim()
    {
        Attempt attempt = Game.Attempt;
        Note next = attempt.Map.Notes.FirstOrDefault(note => note.LastResult == HitResult.None);

        if (next != null)
        {
            attempt.CursorPosition = new(next.X, next.Y);
        }
    }

    private async Task clickModifier()
    {
        var settings = SettingsManager.Instance.Settings;
        bool autoRestart = settings.AutoRestartOnDeath.Value;

        try
        {
            settings.AutoRestartOnDeath.Value = false;
            await play(pickMap(), 1, [new ClickModifier(), new NoFailModifier()]);
            Runner runner = Game.Instance.Runner;

            await waitUntil(
                () =>
                {
                    aim();
                    return Game.Attempt.Hits + Game.Attempt.Misses >= 3;
                },
                30,
                "no notes came"
            );
            check(Game.Attempt.Hits == 0, $"{Game.Attempt.Hits} notes were hit without a click");

            await waitUntil(
                () =>
                {
                    aim();
                    runner.Click();
                    return Game.Attempt.Hits >= 3 || Game.Attempt.Stopped;
                },
                30,
                "clicking hit nothing"
            );
            check(Game.Attempt.Hits >= 3, "clicking hit nothing until the end");
        }
        finally
        {
            settings.AutoRestartOnDeath.Value = autoRestart;
            await leaveGame();
        }
    }

    private Task reverseModifier()
    {
        Map map = new() { Notes = [new(0, 100, -1, 0), new(1, 200, 0, 1), new(2, 300, 1, -1)] };
        new ReverseModifier().ModifyMap(map, null);

        check(map.Notes.Select(note => note.Millisecond).SequenceEqual([100, 200, 300]), "the rhythm changed");
        check(map.Notes.Select(note => (note.X, note.Y)).SequenceEqual([(1, -1), (0, 1), (-1, 0)]), "the positions are not reversed");

        return Task.CompletedTask;
    }

    private async Task unpauseCountdown()
    {
        var settings = SettingsManager.Instance.Settings;
        double countdown = settings.UnpauseCountdown.Value;

        try
        {
            settings.UnpauseCountdown.Value = 1;
            await play(pickMap(), 1, [new AutoplayModifier()]);
            Runner runner = Game.Instance.Runner;
            await waitUntil(() => runner.Playing && Game.Attempt.Progress > 1000, 30, "game did not start");

            PauseMenu menu = descendants<PauseMenu>(Game.Instance).First();
            menu.ShowMenu();
            check(!runner.Playing, "the game did not pause");
            double progress = Game.Attempt.Progress;
            menu.ShowMenu(false);
            await seconds(0.5);
            check(!runner.Playing && Game.Attempt.Progress == progress, "the song went on during the countdown");
            check(
                descendants<Label>(Game.Instance).Any(label => label.Name == "UnpauseCountdown" && label.IsVisibleInTree()),
                "no countdown is shown"
            );
            await waitUntil(() => runner.Playing && Game.Attempt.Progress > progress, 3, "the song did not go on after the countdown");
            check(!descendants<Label>(Game.Instance).Any(label => label.Name == "UnpauseCountdown" && label.Visible), "the countdown stayed");
        }
        finally
        {
            settings.UnpauseCountdown.Value = countdown;
            await leaveGame();
        }
    }

    private async Task scrollKeys()
    {
        var settings = SettingsManager.Instance.Settings;
        (double rate, double distance, double sensitivity, double absolute) = (
            settings.ApproachRate.Value,
            settings.ApproachDistance.Value,
            settings.Sensitivity.Value,
            settings.AbsoluteSensitivity.Value
        );

        async Task scroll(Key key)
        {
            Input.ParseInputEvent(
                new InputEventKey
                {
                    Keycode = key,
                    PhysicalKeycode = key,
                    Pressed = true,
                }
            );
            await frame();
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true });
            await frame();
            Input.ParseInputEvent(
                new InputEventKey
                {
                    Keycode = key,
                    PhysicalKeycode = key,
                    Pressed = false,
                }
            );
            await frame();
        }

        try
        {
            (settings.ApproachRate.Value, settings.ApproachDistance.Value) = (40, 20);
            await play(pickMap(), 1, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing, 30, "game did not start");

            await scroll(Key.S);
            check(settings.Sensitivity.Value != sensitivity || settings.AbsoluteSensitivity.Value != absolute, "S did not change the sensitivity");
            await scroll(Key.A);
            check(
                settings.ApproachRate.Value == 40.5 && Math.Abs(settings.ApproachDistance.Value - 20.25) < 0.001,
                $"A set {settings.ApproachRate.Value} and {settings.ApproachDistance.Value}"
            );
            await scroll(Key.D);
            check(Math.Abs(settings.ApproachDistance.Value - 20.75) < 0.001, $"D set the distance to {settings.ApproachDistance.Value}");
        }
        finally
        {
            settings.ApproachRate.Value = rate;
            settings.ApproachDistance.Value = distance;
            settings.Sensitivity.Value = sensitivity;
            settings.AbsoluteSensitivity.Value = absolute;
            await leaveGame();
        }
    }

    private async Task noteLooks()
    {
        var settings = SettingsManager.Instance.Settings;
        SettingsItem<bool>[] switches =
        [
            settings.HighlightNextNote,
            settings.ApproachColorFade,
            settings.SnapColors,
            settings.NoteNumbers,
            settings.FirstNoteMarker,
            settings.SmartTrail,
        ];
        bool[] before = [.. switches.Select(item => item.Value)];
        (string hit, string miss, double kick) = (settings.HitAnimation.Value, settings.MissAnimation.Value, settings.FovKick.Value);
        string folder = System.Environment.GetEnvironmentVariable("RHYTHIA_TEST_SHOTS");

        try
        {
            foreach (SettingsItem<bool> item in switches)
            {
                item.Value = true;
            }

            settings.FovKick.Value = 5;

            foreach (string kind in HitEffects.KINDS)
            {
                settings.HitAnimation.Value = kind;
                settings.MissAnimation.Value = kind;
                await play(pickMap(), 1, [new AutoplayModifier(), new SpinNotesModifier()]);
                await waitUntil(() => Game.Attempt.Hits >= 5 || Game.Attempt.Stopped, 30, $"{kind}: no note was hit");
                check(Game.Attempt.Hits >= 5 && Game.Attempt.Misses == 0, $"{kind}: {Game.Attempt.Hits} hits, {Game.Attempt.Misses} misses");
                await frame();

                if (folder != null)
                {
                    GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, $"look-{kind}.png"));
                }

                await leaveGame();
            }
        }
        finally
        {
            for (int i = 0; i < switches.Length; i++)
            {
                switches[i].Value = before[i];
            }

            settings.HitAnimation.Value = hit;
            settings.MissAnimation.Value = miss;
            settings.FovKick.Value = kick;
            await leaveGame();
        }
    }

    private async Task menuFont()
    {
        Panel play = await openMenu("Play");
        Label label = descendants<Label>(MapInfo.Instance.InfoContainer ?? (Node)play).First(label => label.Text.Length > 4);

        float width() => label.GetThemeFont("font").GetStringSize("Rhythia Plus WWWiii", HorizontalAlignment.Left, -1, 32).X;

        var setting = SettingsManager.Instance.Settings.MenuFont;
        string before = setting.Value;
        string source =
            DirAccess
                .GetFilesAt(OS.GetEnvironment("WINDIR") != "" ? $"{OS.GetEnvironment("WINDIR")}/Fonts" : "/usr/share/fonts")
                .FirstOrDefault(file => file.Equals("consola.ttf", StringComparison.OrdinalIgnoreCase))
            ?? throw new SkipException("no font to try");
        string name = "smoke-font.ttf";
        string path = $"{CustomFonts.Folder}/{name}";
        Directory.CreateDirectory(CustomFonts.Folder);
        File.Copy($"{OS.GetEnvironment("WINDIR")}/Fonts/{source}", path, true);
        float original = width();

        try
        {
            setting.Value = name;
            CustomFonts.Apply();
            await frame();
            check(
                label.GetThemeFont("font").GetFontName() == "Consolas" && Math.Abs(width() - original) > 1,
                $"the font did not change, the text is {width()} wide"
            );
            setting.Value = CustomFonts.SKIN;
            CustomFonts.Apply();
            await frame();
            check(Math.Abs(width() - original) < 0.01, $"the text was {original} wide and is now {width()}");
        }
        finally
        {
            File.Delete(path);
            setting.Value = before;
            CustomFonts.Apply();
        }
    }

    private async Task appOptions()
    {
        var settings = SettingsManager.Instance.Settings;
        (double pitch, double scale, double space) = (settings.SongPitch.Value, settings.RenderScale.Value, settings.SpaceSpeed.Value);

        try
        {
            settings.SongPitch.Value = 12;
            settings.RenderScale.Value = 50;
            settings.SpaceSpeed.Value = 0;
            await play(pickMap(), 1, [new AutoplayModifier()]);
            await waitUntil(() => Game.Instance.Runner.Playing, 30, "game did not start");
            await seconds(0.3);

            var shift = descendantsEffect();
            check(shift != null && Math.Abs(shift.PitchScale - 2) < 0.01, $"an octave up is a pitch of {shift?.PitchScale}");
            check(Math.Abs(GetTree().Root.Scaling3DScale - 0.5f) < 0.01f, $"the render scale is {GetTree().Root.Scaling3DScale}");
        }
        finally
        {
            settings.SongPitch.Value = pitch;
            settings.RenderScale.Value = scale;
            settings.SpaceSpeed.Value = space;
            await leaveGame();
        }

        static AudioEffectPitchShift descendantsEffect()
        {
            for (int i = 0; i < AudioServer.BusCount; i++)
            {
                if (
                    AudioServer.GetBusEffectCount(i) > 0
                    && AudioServer.IsBusEffectEnabled(i, 0)
                    && AudioServer.GetBusEffect(i, 0) is AudioEffectPitchShift effect
                )
                {
                    return effect;
                }
            }

            return null;
        }
    }
}
