using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Godot;
using util;

/// <summary>
/// Tests of watching, keeping and sharing replays
/// </summary>
public partial class SmokeTestRunner
{
    private void addReplayTests()
    {
        tests.Add(("Replays play slower and faster with the song, and jump between misses", replayPlayback));
        tests.Add(("Replays are imported once, listed and exported, and broken ones are refused", replayLibrary));
        tests.Add(("Only the chosen replays are kept, and others can be saved on the results screen", keepReplays));
    }

    /// <summary>
    /// Writes a replay of the whole map with the cursor going from note to note
    /// </summary>
    private static void writeFullReplay(string path, string mapName, Note[] notes, Func<int, bool> missed, string mods = "Ghost")
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);

        void text(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            writer.Write((uint)bytes.Length);
            writer.Write(bytes);
        }

        writer.Write("phxr"u8);
        writer.Write((byte)2);

        // Speed, start, approach rate and distance, fade, then parallax, field of view, note size and sensitivity
        foreach (double value in new[] { 1, 0, 30, 15, 10.0 })
        {
            writer.Write(value);
        }

        writer.Write(new byte[2]);

        foreach (double value in new[] { 0.1, 70, 0.875, 0.5 })
        {
            writer.Write(value);
        }

        writer.Write((byte)0);
        text(mods);
        text(mapName);
        writer.Write((ulong)notes.Length);
        text("You");
        writer.Write((ulong)notes.Length + 1);

        foreach ((float time, float x, float y) in notes.Select(note => ((float)note.Millisecond, note.X, note.Y)).Prepend((-1000, 0, 0)))
        {
            writer.Write(time);
            writer.Write(x);
            writer.Write(y);
        }

        writer.Write(0UL);
        writer.Write((ulong)notes.Length);
        writer.Write([.. notes.Select((_, i) => missed(i) ? (byte)255 : Scoring.ReplayTiming(5))]);
        writer.Write(0UL);
        writer.Flush();
        writer.Write(SHA256.HashData(stream.ToArray()));
        writer.Flush();
        File.WriteAllBytes(path, stream.ToArray());
    }

    private async Task watchReplay(string path)
    {
        Game.StartQueued = false;
        check(ReplayLibrary.Watch(path), "the replay can't be watched");
        await waitUntil(() => SceneManager.Scene is Game game && game.IsInsideTree() && game.Runner.Playing, 30, "replay did not start");
    }

    private async Task replayPlayback()
    {
        Map map = pickMap();
        Note[] notes = MapParser.Decode(map.FolderPath).Notes;
        string path = Path.Combine(Path.GetTempPath(), "smoke-playback.phxr");

        // Two misses far apart, the first with another right after it
        int first = Array.FindIndex(notes, note => note.Millisecond > notes[0].Millisecond + 3000);
        int second = Array.FindIndex(notes, note => note.Millisecond > notes[first].Millisecond + 4000);
        check(first > 0 && second > first, "the test map is too short");
        writeFullReplay(path, map.Name, notes, i => i == first || i == first + 1 || i == second);

        try
        {
            await watchReplay(path);

            Runner runner = Game.Instance.Runner;
            ReplayManager manager = Game.Instance.ReplayManager;
            ReplayControls controls = descendants<ReplayControls>(Game.Instance).First();
            check(controls.IsVisibleInTree() && rectVisible(controls), "the replay controls are not shown");
            check(manager.MissTimes().Count == 2, $"{manager.MissTimes().Count} misses to jump to instead of 2");

            bool at(double time) => Math.Abs(runner.Attempt.Progress - time) < 300;
            double firstJump = notes[first].Millisecond - 1000;
            double secondJump = notes[second].Millisecond - 1000;

            await pressKey(Key.Right);
            check(at(firstJump), $"the next miss is at {firstJump}, the replay at {runner.Attempt.Progress}");
            await pressKey(Key.Right);
            check(at(secondJump), $"the second miss is at {secondJump}, the replay at {runner.Attempt.Progress}");
            check(runner.Attempt.Misses == 2, $"{runner.Attempt.Misses} misses were counted on the way instead of 2");
            await pressKey(Key.Right);
            check(at(secondJump), "there was another miss to jump to");
            await pressKey(Key.Left);
            check(at(firstJump), $"going back led to {runner.Attempt.Progress}, not {firstJump}");
            check(runner.Attempt.Misses == 0, "misses were still counted after going back before them");

            foreach (double speed in new[] { 0.75, 0.5, 0.25 })
            {
                await pressKey(Key.Down);
                check(runner.PlaybackSpeed == speed, $"the playback speed is {runner.PlaybackSpeed} instead of {speed}");
            }

            foreach (double speed in new[] { 0.25, 2 })
            {
                runner.SetPlaybackSpeed(speed);
                manager.SeekTo(firstJump);
                await seconds(0.5);

                ulong started = Time.GetTicksUsec();
                double from = runner.Attempt.Progress;
                await seconds(1.5);
                double real = (runner.Attempt.Progress - from) / ((Time.GetTicksUsec() - started) / 1000.0);
                check(Math.Abs(real - speed) < speed * 0.1, $"the replay plays at {real:0.00}x instead of {speed}x");

                double song = SoundManager.Song.GetPlaybackPosition() * 1000;
                double expected = runner.Attempt.Progress - runner.Attempt.AudioOffset;
                check(Math.Abs(SoundManager.Song.PitchScale - speed) < 0.2, $"the song plays at {SoundManager.Song.PitchScale}x instead of {speed}x");
                check(Math.Abs(song - expected) < 150, $"at {speed}x the song is at {song:0} and the replay at {expected:0}");
            }

            await pressKey(Key.Escape);
            await seconds(0.4);
            await pressKey(Key.Escape);
            await seconds(0.4);
            check(runner.Playing && Math.Abs(SoundManager.Song.PitchScale - 2) < 0.2, "the pause menu changed the playback speed");

            controls.GetNode<Button>("Speed").EmitSignal(BaseButton.SignalName.Pressed);
            check(runner.PlaybackSpeed == 1 && controls.GetNode<Button>("Speed").Text == "1x", "the speed button does not go back to normal");

            await pressKey(Key.Space);
            check(!runner.Playing, "Space did not pause");
            await pressKey(Key.Right);
            HSlider seek = manager.ReplayViewer.GetNode<HSlider>("Seek");
            check(!runner.Playing, "jumping resumed a paused replay");
            check(Math.Abs(seek.Value - runner.Attempt.Progress / manager.ReplayLength) < 0.001, "the seek bar did not follow a jump while paused");
            check(seek.GetGlobalRect().Position.X >= controls.GetGlobalRect().End.X, "the seek bar is under the buttons");
        }
        finally
        {
            File.Delete(path);
            await leaveGame();
        }

        await play(map, 1, [new AutoplayModifier()]);

        try
        {
            await waitUntil(() => Game.Instance.Runner.Playing, 30, "game did not start");
            await pressKey(Key.Down);
            await pressKey(Key.Right);
            check(Game.Instance.Runner.PlaybackSpeed == 1, "the keys change the speed outside replays");
        }
        finally
        {
            await leaveGame();
        }
    }

    private async Task replayLibrary()
    {
        Map map = pickMap();
        Note[] notes = MapParser.Decode(map.FolderPath).Notes;
        string temp = Path.Combine(Path.GetTempPath(), "smoke-replays");
        Directory.CreateDirectory(temp);
        string file(string name) => Path.Combine(temp, $"{name}.phxr");

        writeFullReplay(file("good"), map.Name, notes, i => i == 3);
        writeFullReplay(file("elsewhere"), "smoke-not-installed", notes, _ => false);
        writeFullReplay(file("outside"), "../../smoke", notes, _ => false);
        byte[] good = File.ReadAllBytes(file("good"));
        File.WriteAllBytes(file("cut"), good[..(good.Length / 2)]);
        File.WriteAllText(file("text"), "not a replay");

        // Says it has far more frames than the file, with a hash that fits
        byte[] huge = [.. good[..^32]];
        int frames = huge.AsSpan().IndexOf("You"u8) + 3;
        BitConverter.GetBytes(ulong.MaxValue / 2).CopyTo(huge, frames);
        File.WriteAllBytes(file("huge"), [.. huge, .. SHA256.HashData(huge)]);

        List<string> created = [];
        int before = ReplayLibrary.List().Count;

        try
        {
            await openMenu("Play");
            MapList.Instance.Select(map, false);

            List<ReplayLibrary.Entry> imported = ReplayLibrary.Import(Directory.GetFiles(temp));
            created.AddRange(imported.Select(entry => entry.Path));
            check(imported.Count == 2, $"{imported.Count} of the replays were accepted instead of 2");
            check(
                ReplayLibrary.Import([file("good")])[0].Path == imported.First(entry => entry.MapID == map.Name).Path,
                "a replay was imported twice"
            );

            List<ReplayLibrary.Entry> list = ReplayLibrary.List();
            check(list.Count == before + 2, $"the list went from {before} to {list.Count} replays");

            ReplayLibrary.Entry entry = list.First(entry => entry.Path == imported.First(entry => entry.MapID == map.Name).Path);
            check(entry.Imported && entry.Passed && entry.Misses == 1 && entry.Hits == notes.Length - 1, $"the replay was read as {entry}");
            check(entry.Modifiers.SequenceEqual(["Ghost"]) && entry.Speed == 1, $"the replay was read as {entry}");
            check(new Replay(entry.Path) is { Valid: true }, "the imported replay can't be played");

            string exported = ReplayLibrary.Export(entry);
            created.Add(exported);
            check(File.ReadAllBytes(exported).AsSpan().SequenceEqual(good), "the exported replay is not the same file");
            check(
                OS.GetUniqueId() == "" || !exported.Contains(OS.GetUniqueId(), StringComparison.Ordinal),
                "the exported name has the computer's id"
            );

            ReplayPopup popup = ReplayPopup.Open(map);
            VBoxContainer rows = descendants<VBoxContainer>(popup).First(box => box.Name == "Rows");
            int mine = list.Count(entry => entry.MapID == map.Name);
            await waitUntil(() => rows.GetChildCount() == Math.Min(mine, 60), 10, $"{rows.GetChildCount()} rows for the map's {mine} replays");

            descendants<Button>(popup).First(button => button.Name == "AllMaps").EmitSignal(BaseButton.SignalName.Pressed);
            check(rows.GetChildCount() == Math.Min(list.Count, 61), $"{rows.GetChildCount()} rows for {list.Count} replays");

            Node missing = rows.GetChildren().First(row => descendants<Label>(row).Any(label => label.Text == "smoke-not-installed"));
            check(descendants<Button>(missing).First(button => button.Name == "Watch").Disabled, "a replay without its map can be watched");

            // Only on request, as it leaves a file in the system's trash
            if (OS.GetEnvironment("RHYTHIA_TEST_TRASH") != "")
            {
                descendants<Button>(missing).First(button => button.Text == "Delete").EmitSignal(BaseButton.SignalName.Pressed);
                await waitUntil(() => rows.GetChildCount() == Math.Min(list.Count - 1, 61), 10, "the deleted replay is still listed");
                check(!File.Exists(imported.First(entry => entry.MapID != map.Name).Path), "the replay was not deleted");
            }

            // The imported one, found by its name and result
            Node row = rows.GetChildren()
                .First(row =>
                    descendants<Label>(row)
                        .Any(label =>
                            label.Text.StartsWith(I18n.Tr("Imported"), StringComparison.Ordinal)
                            && label.Text.Contains(" 1 miss", StringComparison.Ordinal)
                        )
                );
            Game.StartQueued = false;
            descendants<Button>(row).First(button => button.Name == "Watch").EmitSignal(BaseButton.SignalName.Pressed);
            await waitUntil(() => SceneManager.Scene is Game game && game.IsInsideTree() && game.Runner.Playing, 30, "the replay did not start");
            check(!popup.Visible && Game.Attempt.IsReplay, "the list stayed open");
        }
        finally
        {
            foreach (string path in created)
            {
                File.Delete(path);
            }

            Directory.Delete(temp, true);
            await leaveGame();
        }
    }

    private async Task keepReplays()
    {
        const string name = "smoke-keep";
        var settings = SettingsManager.Instance.Settings;
        (bool record, string keep) = (settings.RecordReplays.Value, settings.KeepReplays.Value);
        List<string> created = [];

        // A map with a single note in the middle, so doing nothing is a perfect run
        async Task<string> run(string setting, bool giveUp = false)
        {
            settings.KeepReplays.Value = setting;
            Game.StartQueued = false;
            Game.Play(findMap(name), 1, 0, new CameraLock(), []);
            await waitUntil(() => SceneManager.Scene is Game game && game.IsInsideTree() && game.Runner.Playing, 30, "game did not start");
            await seconds(0.3);

            if (giveUp)
            {
                Game.Instance.Runner.GiveUp();
            }

            await waitUntil(() => Game.Attempt.Stopped && SceneManager.Scene is Results results && results.IsInsideTree(), 30, "no results");
            await seconds(0.5);
            check(giveUp || Game.Attempt is { Alive: true, Qualifies: true, Hits: 1 }, "the run did not pass");
            check(File.Exists(Game.Attempt.ReplayPath), $"no replay of a run with \"{setting}\"");
            created.Add(Game.Attempt.ReplayPath);

            return Game.Attempt.ReplayPath;
        }

        Button saveButton() => SceneManager.Scene.GetNodeOrNull<Button>("Footer/SaveReplay");

        await openMenu("Play");
        await withMap(
            name,
            async _ =>
            {
                try
                {
                    settings.RecordReplays.Value = true;

                    check(ReplayLibrary.IsUnsaved(await run(ReplayLibrary.KEEP_PASSES, true)), "a failed run was kept with only passes");
                    check(!ReplayLibrary.IsUnsaved(await run(ReplayLibrary.KEEP_BESTS)), "the first pass was not kept as a personal best");
                    check(saveButton() == null, "a saved replay can be saved again");
                    check(Directory.GetFiles(ReplayLibrary.UnsavedFolder).Length == 0, "the replay of the run before is still there");
                    check(ReplayLibrary.IsUnsaved(await run(ReplayLibrary.KEEP_BESTS)), "an equal score was kept as a personal best");
                    check(!ReplayLibrary.IsUnsaved(await run(ReplayLibrary.KEEP_PASSES)), "a pass was not kept");
                    check(!ReplayLibrary.IsUnsaved(await run(ReplayLibrary.KEEP_ALL, true)), "a failed run was not kept with all runs");

                    string path = await run(ReplayLibrary.KEEP_NONE);
                    check(ReplayLibrary.IsUnsaved(path), "a run was kept without asking");
                    check(new Replay(path).Valid, "the replay can't be watched before it is saved");

                    Button save = saveButton();
                    Button watch = SceneManager.Scene.GetNode<Button>("Footer/Replay");
                    check(save != null && rectVisible(save), "no button to save the replay");
                    check(save.GetGlobalRect().End.X <= watch.GetGlobalRect().Position.X, "the buttons are on top of each other");

                    if (OS.GetEnvironment("RHYTHIA_TEST_SHOTS") is string folder && folder != "")
                    {
                        GetViewport().GetTexture().GetImage().SavePng($"{folder}/results-save.png");
                    }

                    save.EmitSignal(BaseButton.SignalName.Pressed);
                    created.Add(Game.Attempt.ReplayPath);
                    check(!File.Exists(path) && File.Exists(Game.Attempt.ReplayPath) && save.Disabled, "the button did not save the replay");
                    check(ReplayLibrary.List().Any(entry => entry.MapID == name && entry.Passed), "the saved replay is not listed");
                }
                finally
                {
                    settings.RecordReplays.Value = record;
                    settings.KeepReplays.Value = keep;
                    await leaveGame();

                    foreach (string path in created.Append($"{Leaderboard.Folder}/{name}"))
                    {
                        File.Delete(path);
                    }
                }
            }
        );
    }

    /// <summary>
    /// Screenshots of the replay list and a replay
    /// </summary>
    private async Task captureReplays(Func<string, Task> shot)
    {
        Map map = pickMap();
        Note[] notes = MapParser.Decode(map.FolderPath).Notes;
        string path = $"{ReplayLibrary.Folder}/smoke-shot.phxr";
        writeFullReplay(path, map.Name, notes, i => i % 17 == 9);

        try
        {
            ReplayPopup popup = ReplayPopup.Open();
            await seconds(1);
            await shot("replays");
            popup.Hide();

            await watchReplay(path);
            await pressKey(Key.Right);
            await pressKey(Key.Down);
            await seconds(1.2);
            await shot("replay");
        }
        finally
        {
            await leaveGame();
            File.Delete(path);
        }
    }
}
