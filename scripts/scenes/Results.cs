using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using util;

public partial class Results : BaseScene
{
    private SettingsProfile settings;

    private static Panel footer;
    private static Panel holder;
    private static TextureRect cover;

    public static double LastFrame = 0;
    public static Vector2 MousePosition = Vector2.Zero;

    public override void _Ready()
    {
        base._Ready();

        settings = SettingsManager.Instance.Settings;

        footer = GetNode<Panel>("Footer");
        holder = GetNode<Panel>("Holder");
        cover = GetNode<TextureRect>("Cover");

        // stops menu music after going to results scene
        SoundManager.MenuMusic?.Stop();

        Input.MouseMode = settings.UseCursorInMenus ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;
        MenuCursor.Instance.Visible = settings.UseCursorInMenus;

        var attempt = Game.Attempt;

        holder.GetNode<Label>("Title").Text = (attempt.IsReplay ? "[REPLAY] " : "") + attempt.Map.PrettyTitle;
        holder.GetNode<Label>("Difficulty").Text = attempt.Map.DifficultyName;
        holder.GetNode<Label>("Mappers").Text = I18n.Tr("by {0}", attempt.Map.PrettyMappers);
        holder.GetNode<Label>("Accuracy").Text = $"{attempt.Accuracy:F2}%";
        holder.GetNode<Label>("Score").Text = $"{util.String.PadMagnitude(attempt.Score)}";
        holder.GetNode<Label>("Hits").Text = $"{util.String.PadMagnitude(attempt.Hits)} / {util.String.PadMagnitude(attempt.Sum)}";
        holder.GetNode<Label>("Grade").Text = attempt.FinalGrade;
        showTimings(attempt);
        showDeaths(attempt);
        holder.GetNode<Label>("Status").Text =
            attempt.IsReplay ? attempt.Replays[0].Status
            : attempt.Alive ? (attempt.Qualifies ? "PASSED" : "DISQUALIFIED")
            : "FAILED";
        holder.GetNode<Label>("Speed").Text = $"{attempt.Speed:F2}x";

        HBoxContainer modifiersContainer = holder.GetNode("Modifiers").GetNode<HBoxContainer>("HBoxContainer");
        TextureRect modTemplate = modifiersContainer.GetNode<TextureRect>("ModifierTemplate");

        foreach (var mod in attempt.Modifiers)
        {
            TextureRect icon = modTemplate.Duplicate() as TextureRect;

            icon.Visible = true;
            icon.Texture = util.Misc.GetModIcon(mod.Name);

            modifiersContainer.AddChild(icon);
        }

        if (attempt.Map.CoverBuffer != null)
        {
            Image img = util.Misc.LoadImageFromBuffer(attempt.Map.CoverBuffer);
            if (img != null)
            {
                cover.Texture = ImageTexture.CreateFromImage(img);
                GetNode<TextureRect>("CoverBackground").Texture = cover.Texture;
            }
        }

        // if (SettingsManager.Instance.Settings.AutoplayJukebox.Value && LegacyRunner.CurrentAttempt.Map.AudioBuffer != null)

        if (!attempt.Alive && !attempt.IsReplay && settings.StopMusicOnDeath)
        {
            SoundManager.Song.Stop();
        }
        else if (attempt.Map.AudioBuffer != null)
        {
            if (!SoundManager.Song.Playing)
            {
                SoundManager.Song.Play();
            }
        }

        SoundManager.Song.PitchScale = (float)attempt.Speed;

        if (!attempt.Map.Ephemeral)
        {
            // SoundManager.JukeboxIndex = SoundManager.JukeboxQueueInverse[attempt.Map.ID];
        }

        Button replayButton = footer.GetNode<Button>("Replay");

        footer.GetNode<Button>("Back").Pressed += Stop;
        footer.GetNode<Button>("Play").Pressed += Replay;
        replayButton.Visible = !attempt.Map.Ephemeral;

        if (!File.Exists(attempt.ReplayPath) && !attempt.IsReplay)
        {
            // This can be multiple reasons, so I am just going to disable the notification
            // _ = ToastNotification.Notify("Replay desync detected! Sum didn't match notes hit", 2);
            replayButton.Visible = false;
        }

        replayButton.Pressed += () =>
        {
            string path = replayPath(attempt);

            if (File.Exists(path))
            {
                SoundManager.Song.Stop();
                ReplayLibrary.Watch(path);
            }
        };

        addSaveButton(attempt, replayButton);
    }

    private static string replayPath(Attempt attempt) => attempt.IsReplay ? ReplayLibrary.PathOf(attempt.Replays[0].ID) : attempt.ReplayPath;

    /// <summary>
    /// A button to keep the run's replay when the settings don't already do that
    /// </summary>
    private static void addSaveButton(Attempt attempt, Button replayButton)
    {
        string path = replayPath(attempt);

        if (!replayButton.Visible || path == null || !ReplayLibrary.IsUnsaved(path))
        {
            return;
        }

        Button save = (Button)replayButton.Duplicate((int)DuplicateFlags.Groups);
        save.Name = "SaveReplay";
        save.Text = "Save Replay";
        save.OffsetRight = replayButton.OffsetRight - replayButton.GetCombinedMinimumSize().X - 24;
        save.Pressed += () =>
        {
            try
            {
                attempt.ReplayPath = ReplayLibrary.Keep(path);
                save.Text = "Saved";
                save.Disabled = true;
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
                _ = ToastNotification.Notify("Could not save the replay", 2);
            }
        };
        footer.AddChild(save);
    }

    /// <summary>
    /// Counts of each hit timing and the misses, under the score
    /// </summary>
    private static void showTimings(Attempt attempt)
    {
        HBoxContainer row = holder.GetNode<HBoxContainer>("Timings");
        Label template = row.GetNode<Label>("Template");

        void add(string name, string text, long count, Color color)
        {
            Label label = (Label)template.Duplicate();
            label.Name = name;
            label.Text = $"{text} {util.String.PadMagnitude(count)}";
            label.Modulate = color;
            label.Visible = true;
            row.AddChild(label);
        }

        add("Perfect", I18n.Tr("Perfect"), attempt.Counter.Count(HitTiming.Perfect), Scoring.TimingColor(HitTiming.Perfect));
        add("Great", I18n.Tr("Great"), attempt.Counter.Count(HitTiming.Great), Scoring.TimingColor(HitTiming.Great));
        add("Okay", I18n.Tr("Okay"), attempt.Counter.Count(HitTiming.Okay), Scoring.TimingColor(HitTiming.Okay));
        add("Bad", I18n.Tr("Bad"), attempt.Counter.Count(HitTiming.Bad), Scoring.TimingColor(HitTiming.Bad));
        add("Missed", I18n.Tr("Missed"), attempt.Misses, new(0xff5a5aff));
    }

    /// <summary>
    /// How often and where a run with No Fail would have ended
    /// </summary>
    private static void showDeaths(Attempt attempt)
    {
        if (attempt.Deaths.Count == 0)
        {
            return;
        }

        const int listed = 5;
        string times = string.Join(", ", attempt.Deaths.Take(listed).Select(time => util.String.FormatTime(time / 1000)));

        HBoxContainer row = holder.GetNode<HBoxContainer>("Timings");
        Label label = (Label)row.GetNode<Label>("Template").Duplicate();
        label.Name = "Deaths";
        label.Text = I18n.TrN("{0} death", "{0} deaths", attempt.Deaths.Count, attempt.Deaths.Count);
        label.Text += $" ({times}{(attempt.Deaths.Count > listed ? ", ..." : "")})";
        label.Modulate = new(0xffff00ff);
        label.Visible = true;
        row.AddChild(label);
    }

    public override void _Process(double delta)
    {
        ulong now = Time.GetTicksUsec();
        delta = (now - LastFrame) / 1000000;
        LastFrame = now;

        Vector2 size = GetViewport().GetVisibleRect().Size;

        holder.Position = holder.Position.Lerp((size / 2 - MousePosition) * (8 / size.Y), Math.Min(1, (float)delta * 16));
    }

    public override void _Input(InputEvent @event)
    {
        // The settings can be open on top, where Escape closes them and other keys are typed or bound
        if (SettingsManager.Shown)
        {
            return;
        }

        if (@event is InputEventKey { Pressed: true, Echo: false } eventKey)
        {
            Key key = PlayerInputController.KeyOf(eventKey);

            if (key == SettingsProfile.ParseKey(settings.KeyRestart, Key.Quoteleft))
            {
                Replay();
            }
            // Escape always leaves, also when another key pauses the game
            else if (key == Key.Escape || key == SettingsProfile.ParseKey(settings.KeyPause, Key.Escape))
            {
                Stop();
            }
        }
        else if (@event is InputEventMouseButton eventMouseButton && eventMouseButton.Pressed)
        {
            switch (eventMouseButton.ButtonIndex)
            {
                case MouseButton.Xbutton1:
                    Stop();
                    break;
            }
        }
    }

    public override void Load()
    {
        base.Load();

        DisplayServer.WindowSetVsyncMode(
            SettingsManager.Instance.Settings.VSyncMenus ? DisplayServer.VSyncMode.Adaptive : DisplayServer.VSyncMode.Disabled
        );
    }

    public void UpdateVolume()
    {
        // SoundManager.Song.VolumeDb = (float)SoundManager.ComputeVolumeDb((float)settings.VolumeMusic.Value, (float)settings.VolumeMaster.Value, 70);
        SoundManager.Song.VolumeDb =
            -80 + 70 * (float)Math.Pow(settings.VolumeMusic.Value / 100, 0.1) * (float)Math.Pow(settings.VolumeMaster.Value / 100, 0.1);
    }

    public static void Replay()
    {
        var attempt = Game.Attempt;

        Map map = MapParser.Decode(attempt.Map.FolderPath);
        map.Ephemeral = attempt.Map.Ephemeral;
        // Decode gives a fresh map with no database id or offset; carry them over so the
        // retry uses the per-map offset and counts the play on the library entry
        map.Id = attempt.LibraryMap?.Id ?? 0;
        map.LocalOffset = attempt.Map.LocalOffset;
        SoundManager.Song.Stop();

        Game.Play(map, attempt.Speed, attempt.StartFrom, attempt.CameraMode, attempt.Modifiers);
    }

    public static void Stop()
    {
        if (Rhythia.TempMode)
        {
            Rhythia.Quit();
        }
        else
        {
            SceneManager.Load("res://scenes/main_menu.tscn");
        }

        //     if (!SettingsManager.Instance.Settings.AutoplayJukebox.Value)
        //     {
        //         SoundManager.StopScopedSession();
        //     }

        //     SoundManager.Song.PitchScale = (float)Lobby.Speed;
        //     SoundManager.UpdateVolume();
    }
}
