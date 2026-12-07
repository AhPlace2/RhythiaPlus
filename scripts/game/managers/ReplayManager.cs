using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Godot;
using util;

public partial class ReplayManager : Node
{
    public enum Mode
    {
        NONE,
        RECORD,
        PLAYBACK,
    }

    [Export]
    public Runner Runner { get; set; }

    [Export]
    public Mode CurrentMode { get; set; }

    [Export]
    public Panel ReplayViewer { get; set; }

    [Export]
    public CursorManager CursorManager { get; private set; }

    private static readonly double[] playback_speeds = [0.1, 0.25, 0.5, 0.75, 1, 1.5, 2, 3, 4];

    public bool ViewerVisible;
    public bool CanShow;

    // only public variable because of Game
    public static TextureButton SeekerPause;
    private static Panel orthogonalPanel;
    private static Label seekerTime;
    private static Label tip;
    private static Panel background;
    private static HSlider seekerTimeline;
    private static ReplayControls controls;
    private static bool seekerHovered;
    public float ReplayLength;
    public string ReplayPath;
    public Vector2 CursorPosition { get; private set; }

    /// <summary>
    /// The time of the map the cursor is shown at. The map can be a frame ahead of it.
    /// </summary>
    public double CursorTime { get; private set; }

    /// <summary>
    /// The replay the watched one is compared with, null if there is none
    /// </summary>
    public ReplayRun Comparison
    {
        get => comparedAttempt == Runner.Attempt ? field : null;
        private set;
    }

    /// <summary>
    /// The watched replay, counted from the same note as <see cref="Comparison"/>
    /// </summary>
    public ReplayRun Watched { get; private set; }

    private Attempt comparedAttempt;
    private Godot.FileAccess file;
    private ulong statusOffset,
        frameCountOffset;

    public void NewReplay(Attempt attempt)
    {
        var settings = attempt.Settings;

        if (!settings.RecordReplays || Rhythia.TempMode)
            return;

        // Left open when the run before could not be saved
        file?.Close();
        ReplayPath = ReplayLibrary.NewFile(attempt.ID);

        file = Godot.FileAccess.Open(ReplayPath, Godot.FileAccess.ModeFlags.Write);

        if (file == null)
        {
            Logger.Error($"Could not record a replay to {ReplayPath}: {Godot.FileAccess.GetOpenError()}");
            _ = ToastNotification.Notify("Could not save the replay", 2);
            return;
        }

        file.StoreString("phxr"); // sig
        file.Store8(2); // replay file version (2: hit timings scaled by 254f / 55f instead of the integer 4)

        file.StoreDouble(attempt.Speed);
        file.StoreDouble(attempt.StartFrom);
        file.StoreDouble(settings.ApproachRate);
        file.StoreDouble(settings.ApproachDistance);
        file.StoreDouble(settings.FadeIn);
        // file.Store8((byte)(settings.FadeOut ? 1 : 0));
        file.Store8((byte)(settings.FadeOut > 0 ? 1 : 0));
        file.Store8((byte)(settings.Pushback ? 1 : 0));
        file.StoreDouble(settings.CameraParallax);
        file.StoreDouble(settings.FoV.Value);
        file.StoreDouble(settings.NoteSize);
        file.StoreDouble(settings.Sensitivity);

        statusOffset = (uint)file.GetPosition();
        file.Store8(0);

        var mods = Runner.Attempt.Modifiers.Select(mod => mod.Name);

        // temp until replays are redone
        if (Runner.Attempt.CameraMode.Name == "Spin")
        {
            mods = mods.Append("Spin");
        }

        string serializedMods = string.Join("_", mods);
        string mapName = Path.GetFileName(attempt.Map.FolderPath);
        string player = "You";

        void storeSizedString(string data)
        {
            // StoreString writes UTF-8, so the prefix must be the UTF-8 byte count, not the char count
            file.Store32((uint)System.Text.Encoding.UTF8.GetByteCount(data));
            file.StoreString(data);
        }

        storeSizedString(serializedMods);
        storeSizedString(mapName);
        file.Store64((ulong)attempt.Map.Notes.Length);
        storeSizedString(player);

        frameCountOffset = (uint)file.GetPosition();
        file.Store64(0); // reserve frame count
    }

    public void SaveReplay(Attempt attempt)
    {
        if (file == null || !file.IsOpen())
        {
            return;
        }

        file.Seek(statusOffset);
        file.Store8((byte)(attempt.Alive ? (attempt.Qualifies ? 0 : 1) : 2));
        file.Seek(frameCountOffset);
        file.Store64((ulong)attempt.ReplayFrames.Count);

        foreach (float[] frame in attempt.ReplayFrames)
        {
            file.StoreFloat(frame[0]);
            file.StoreFloat(frame[1]);
            file.StoreFloat(frame[2]);
        }

        // a later note can be judged while an earlier one is still in its hit window, so judged notes aren't
        // always FirstNote..FirstNote+Sum; store up to the last judged note and mark unjudged ones in between as 255
        int low = Math.Min((int)attempt.FirstNote, attempt.HitsInfo.Length);
        int high = low;

        for (int i = Math.Min(attempt.Map.Notes.Length, attempt.HitsInfo.Length) - 1; i >= low; i--)
        {
            if (attempt.Map.Notes[i].LastResult != HitResult.None)
            {
                high = i + 1;
                break;
            }
        }

        file.Seek(file.GetLength());
        file.Store64((ulong)low);
        file.Store64((ulong)(high - low));

        float[] hitsInfo = attempt.HitsInfo[low..high];

        for (int i = 0; i < hitsInfo.Length; i++)
        {
            bool judged = attempt.Map.Notes[low + i].LastResult != HitResult.None;

            file.Store8((byte)(!judged || hitsInfo[i] == -1 ? 255 : Scoring.ReplayTiming(hitsInfo[i])));
        }

        file.Store64((ulong)attempt.ReplaySkips.Count);

        foreach (float skip in attempt.ReplaySkips)
        {
            file.StoreFloat(skip);
        }

        file.Close();

        // open replay to store hash
        file = Godot.FileAccess.Open(ReplayPath, Godot.FileAccess.ModeFlags.ReadWrite);
        ulong length = file.GetLength();
        byte[] hash = SHA256.HashData(file.GetBuffer((long)length));
        file.StoreBuffer(hash);

        file.Close();

        attempt.ReplayPath = ReplayPath;

        if (ReplayLibrary.ShouldKeep(attempt))
        {
            attempt.ReplayPath = ReplayPath = ReplayLibrary.Keep(ReplayPath);
        }
    }

    public void InitReplayLength()
    {
        if (Runner?.Attempt == null || !Runner.Attempt.IsReplay)
            return;
        ReplayLength = Runner.Attempt.MaxReplayLength;
    }

    public override void _Ready()
    {
        base._Ready();

        // this entire code lowkey sucks, so i am just copy and pasting it because i am lazy -fog
        orthogonalPanel = ReplayViewer.GetNode<Panel>("OrthogonalPanel");
        SeekerPause = ReplayViewer.GetNode<TextureButton>("Pause");
        seekerTime = ReplayViewer.GetNode<Label>("Time");
        tip = ReplayViewer.GetNode<Label>("Tip");
        background = ReplayViewer.GetNode<Panel>("Background");
        seekerTimeline = ReplayViewer.GetNode<HSlider>("Seek");
        CursorManager ??= GetNode<CursorManager>("CursorManager");

        ReplayViewer.GetParent().CallDeferred(Node.MethodName.AddChild, new ReplayAnalysisOverlay { ReplayManager = this });

        controls = new ReplayControls { ReplayManager = this };
        ReplayViewer.AddChild(controls);
        seekerTimeline.OffsetLeft = ReplayControls.LEFT + ReplayControls.WIDTH + 20;

        SeekerPause.Pressed += TogglePause;

        seekerTimeline.ValueChanged += value =>
        {
            string current = $"{util.String.FormatTime(value * ReplayLength / 1000)}";
            string end = $"{util.String.FormatTime(ReplayLength / 1000)}";
            seekerTime.Text = $"{current} / {end}";
        };

        seekerTimeline.DragEnded += _ =>
        {
            SeekTo(seekerTimeline.Value * ReplayLength);
            seekerTimeline.ReleaseFocus();
        };

        seekerTimeline.FocusEntered += () =>
        {
            seekerHovered = true;
        };
        seekerTimeline.FocusExited += () =>
        {
            seekerHovered = false;
        };
    }

    public override void _Process(double delta)
    {
        if (!Runner.Attempt.IsReplay || !Runner.Playing)
            return;

        if (!seekerHovered)
        {
            seekerTimeline.Value = Runner.Attempt.Progress / Runner.Attempt.MaxReplayLength;

            if (Runner.Attempt.Progress > ReplayLength && Runner.Playing)
            {
                TogglePause();
            }
        }

        updateCursors();
    }

    public void ShowReplayViewer(Attempt attempt, bool? show = null)
    {
        ViewerVisible = show ?? !ViewerVisible;
        bool visible = ViewerVisible && attempt.IsReplay;

        SeekerPause.Visible = visible;
        seekerTime.Visible = visible;
        seekerTimeline.Visible = visible;
        controls.Visible = visible;
        tip.Visible = visible;
        background.Visible = visible;

        if (attempt.IsReplay)
        {
            Input.MouseMode = visible ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Hidden;
        }
    }

    public void ShowOrthonogalCamera(Attempt attempt, bool? show = null)
    {
        CanShow = show ?? !CanShow;
        bool visible = CanShow && attempt.IsReplay;

        orthogonalPanel.Visible = visible && attempt.IsReplay;
    }

    public void TogglePause()
    {
        Runner.Pause();

        string texturePath = Runner.Playing ? "res://textures/ui/pause.png" : "res://textures/ui/play.png";

        SeekerPause.TextureNormal = GD.Load<Texture2D>(texturePath);
    }

    /// <summary>
    /// Jumps to a time of the map in milliseconds
    /// </summary>
    public void SeekTo(double seekedTime)
    {
        var att = Runner.Attempt;

        att.Counter.Reset();
        att.Health = 100;
        att.HealthStep = 15;
        att.Alive = true;
        att.Qualifies = true;
        att.Deaths.Clear();
        Runner.HudManager.ShowDeaths(0);

        for (int i = 0; i < att.Map.Notes.Length; i++)
        {
            var note = att.Map.Notes[i];

            note.Hittable = false;
            note.LastResult = HitResult.None;

            if (note.Millisecond > Math.Max(att.Progress, seekedTime))
            {
                break;
            }
            else if (note.Millisecond < seekedTime && note.Index >= (int)att.FirstNote)
            {
                bool missed = att.Replays[0].Notes[i] == -1;

                if (missed)
                {
                    note.Miss(Runner, false);
                }
                else
                {
                    note.Hit(Runner, false);
                }
            }
        }

        if (att.Progress > ReplayLength && seekedTime <= ReplayLength && !Runner.Playing)
        {
            TogglePause();
        }

        Runner.Seek(seekedTime);
        Runner.EmitSignal(Runner.SignalName.AttemptStatsUpdated, att);

        // rewind every replay's cursor; updateCursors walks each one forward to the new position
        for (int i = 0; i < att.Replays.Length; i++)
        {
            att.Replays[i].FrameIndex = 0;
        }

        updateCursors();

        // Follows by itself only while playing
        seekerTimeline.Value = att.Progress / ReplayLength;
    }

    /// <summary>
    /// The time before a miss that a jump to it goes to
    /// </summary>
    private double missLead => 1000 * Runner.Speed;

    /// <summary>
    /// When the misses of the replay are. Ones right after each other only count once, as they are seen together.
    /// </summary>
    public List<int> MissTimes()
    {
        Attempt attempt = Runner.Attempt;
        Replay replay = attempt.Replays[0];
        (int first, int last) = replay.PlayedRange(attempt.Map.Notes.Length);

        List<int> times = [];
        int? previous = null;

        for (int i = first; i < last; i++)
        {
            if (replay.Notes[i] != -1)
            {
                continue;
            }

            int time = attempt.Map.Notes[i].Millisecond;

            if (previous == null || time - previous > missLead / 2)
            {
                times.Add(time);
            }

            previous = time;
        }

        return times;
    }

    /// <summary>
    /// Goes to shortly before the next or previous miss
    /// </summary>
    public void JumpToMiss(bool next)
    {
        if (Runner.Attempt?.IsReplay != true)
        {
            return;
        }

        double progress = Runner.Attempt.Progress;
        IEnumerable<double> jumps = MissTimes().Select(time => time - missLead);

        // Going back leaves some time to press the key again before it finds the same miss
        double? target = next
            ? jumps.Where(time => time > progress + 10).Cast<double?>().FirstOrDefault()
            : jumps.Where(time => time < progress - missLead / 2).Cast<double?>().LastOrDefault();

        if (target is double time)
        {
            SeekTo(time);
        }
        else
        {
            SoundManager.ShowValue(I18n.Tr(next ? "No more misses" : "No earlier misses"));
        }
    }

    /// <summary>
    /// Plays the replay one step slower or faster, or at its normal speed with 0
    /// </summary>
    public void ChangePlaybackSpeed(int step)
    {
        if (Runner.Attempt?.IsReplay != true)
        {
            return;
        }

        int index = Array.IndexOf(playback_speeds, step == 0 ? 1 : Runner.PlaybackSpeed) + step;
        Runner.SetPlaybackSpeed(playback_speeds[Math.Clamp(index, 0, playback_speeds.Length - 1)]);
        controls.UpdateSpeed();

        // The controls can be hidden
        if (!ViewerVisible)
        {
            SoundManager.ShowValue(controls.SpeedText);
        }
    }

    /// <summary>
    /// Shows another replay of the same map next to the watched one, or no other with null
    /// </summary>
    public void Compare(string path)
    {
        Comparison = Watched = null;
        comparedAttempt = null;

        if (path == null || Runner.Attempt?.IsReplay != true)
        {
            return;
        }

        try
        {
            Replay replay = new(path);
            Note[] notes = Runner.Attempt.Map.Notes;

            // It says itself what is wrong with it
            if (!replay.Valid || replay.Notes.Length != notes.Length)
            {
                return;
            }

            Replay watched = Runner.Attempt.Replays[0];
            int from = Math.Max(watched.PlayedRange(notes.Length).First, replay.PlayedRange(notes.Length).First);

            Watched = new(watched, notes, from);
            Comparison = new(replay, notes, from);
            comparedAttempt = Runner.Attempt;
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
            _ = ToastNotification.Notify("Replay file corrupted", 2);
        }
    }

    private void updateCursors()
    {
        CursorTime = Runner.Attempt.Progress;

        for (int i = 0; i < Runner.Attempt.Replays.Length; i++)
        {
            // Replay is a struct: take a reference so the advanced FrameIndex is kept
            ref var replay = ref Runner.Attempt.Replays[i];

            if (replay.FrameIndex == replay.Frames.Length - 1)
                continue;

            // advance frame forward deterministically making sure frames only advance when allowed
            while (replay.FrameIndex < replay.Frames.Length - 1 && Runner.Attempt.Progress >= replay.Frames[replay.FrameIndex + 1].Progress)
            {
                replay.FrameIndex++;

                if (replay.FrameIndex == replay.Frames.Length - 1)
                {
                    CursorManager.HideCursor(i, false);
                    continue;
                }
            }

            int next = Math.Min(replay.FrameIndex + 1, replay.Frames.Length - 1);

            var currentFrame = replay.Frames[replay.FrameIndex];
            var nextFrame = replay.Frames[next];

            double inverse = Mathf.InverseLerp(currentFrame.Progress, nextFrame.Progress, Runner.Attempt.Progress);

            Vector2 cursorPos = currentFrame.CursorPosition.Lerp(nextFrame.CursorPosition, (float)Math.Clamp(inverse, 0, 1));

            CursorPosition = cursorPos;

            CursorManager.UpdateCursor(CursorPosition, i);
            CursorManager.ShowCursor(i);
        }
    }
}
