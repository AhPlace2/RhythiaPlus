using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Godot;

public partial class Runner : Node3D
{
    [Signal]
    public delegate void AttemptStatsUpdatedEventHandler(Attempt attempt);

    [Signal]
    public delegate void SkipAvailableEventHandler(Attempt attempt);

    [Signal]
    public delegate void HitResultChangedEventHandler(int noteIndex, HitResult hitResult);

    /// <summary>
    /// A note was hit: its index, the points it gave and its timing
    /// </summary>
    public event Action<int, double, HitTiming> NoteHit;

    [Export]
    public HudManager HudManager;

    public Attempt Attempt;
    public Dictionary<Type, int> ObjectIndicesStart = [];
    public Dictionary<Type, int> ObjectIndicesEnd = [];

    public Map Map;
    public double Speed = 1;

    /// <summary>
    /// How fast a replay is played, on top of the speed of its run. Always 1 outside replays.
    /// </summary>
    public double PlaybackSpeed { get; private set; } = 1;

    /// <summary>
    /// How fast the song plays
    /// </summary>
    public double SongSpeed => Speed * PlaybackSpeed;

    /// <summary>
    /// Seconds the game has been slowing down after a death (see <see cref="SettingsProfile.DeathSlowdown"/>), or -1
    /// </summary>
    private double dyingFor = -1;
    private const double death_slowdown_seconds = 1;

    // How far the view is zoomed in by the last hits, in degrees, and how fast that goes away
    private double fovKick;
    private const double fov_kick_fade = 12;
    public bool Paused = false;
    public bool Playing = false;
    public bool StopQueued = false;

    private SettingsProfile settings;
    private AutoplayHandler autoplayHandler;
    private double lastFrame = Time.GetTicksUsec();
    private bool firstFrame = true;
    private bool eventsConnected = false;
    private bool autoplayEnabled = false;
    private double? hitResultProgressOverride = null;
    private double[] noteTimestamps;
    private double panelOffset = 0;
    private Vector2 gridOriginalSize;
    private QuadMesh gridMesh;
    private QuadMesh gridGuidesMesh;

    [ExportCategory("Settings")]
    [Export]
    public bool NotesOnly = false;

    [ExportCategory("Nodes")]
    [Export]
    public Camera3D Camera;

    // The skin's video, which repeats, or the map's own, which follows the song
    private VideoBackground backgroundVideo;
    private VideoBackground mapVideo;

    /// <summary>
    /// Seconds the map's video takes to fade in before the song starts, and out when it ends before the song
    /// </summary>
    private const double map_video_fade = 0.5;

    // The skin's look on the HUD
    private HudSkin hudSkin;

    // Skin effects: hit effects with the notes, shapes over the background
    private HitEffects hitEffects;
    private BackgroundEffects backgroundEffects;
    private FailVignette failVignette;

    [Export]
    public Godot.Collections.Array<Renderer> Renderers;

    [Export]
    public MeshInstance3D Grid;

    [Export]
    public MeshInstance3D GridGuides;

    [Export]
    public MeshInstance3D PanelLeft;

    [Export]
    public MeshInstance3D PanelRight;

    [Export]
    public MeshInstance3D Cursor;

    public override void _Ready()
    {
        base._Ready();

        HudManager ??= GetNode<HudManager>("HUD");
        Camera ??= GetNode<Camera3D>("Camera3D");
        // Exported node arrays can come back empty when a build was exported before its C# assembly was compiled
        if (Renderers == null || Renderers.Count == 0)
        {
            Renderers = [];

            foreach (Node child in GetNode("Renderers").GetChildren())
            {
                if (child is Renderer renderer)
                {
                    Renderers.Add(renderer);
                }
            }
        }
        Grid ??= HudManager.GetNode<MeshInstance3D>("Grid");
        GridGuides ??= Grid.GetNode<MeshInstance3D>("GridGuides");
        PanelLeft ??= HudManager.GetNode<MeshInstance3D>("PanelLeft");
        PanelRight ??= HudManager.GetNode<MeshInstance3D>("PanelRight");
        Cursor ??= GetNode<MeshInstance3D>("Cursor");

        hudSkin = new HudSkin(this, HudManager, Camera, PanelLeft, PanelRight);
        gridMesh = (QuadMesh)Grid.Mesh;
        gridGuidesMesh = (QuadMesh)GridGuides.Mesh;
    }

    /// <summary>
    /// Starts the skin's hit effect for this game
    /// </summary>
    private void applySkinEffects()
    {
        if (hitEffects == null || !IsInstanceValid(hitEffects))
        {
            hitEffects = new HitEffects { Name = "HitEffects" };
            Renderers[0].AddChild(hitEffects);
        }

        hitEffects.Setup(this, settings);

        if (FailVignette.Wanted(SkinManager.Instance.Skin.Style) && (failVignette == null || !IsInstanceValid(failVignette)))
        {
            failVignette = new FailVignette();
            AddChild(failVignette);
        }

        failVignette?.Setup(this);
    }

    /// <summary>
    /// The map's own video if it should play, with the player's own settings, also in replays. The file may not exist.
    /// </summary>
    private static string mapVideoPath(Attempt attempt) =>
        SettingsManager.Instance.Settings.MapVideos && attempt.LibraryMap?.VideoOff != true ? MapUtil.VideoPath(attempt.Map) : null;

    private static string skinVideoPath()
    {
        SkinProfile skin = SkinManager.Instance.Skin;

        return skin.BackgroundLayers.Exists(layer => layer.Layer.File == BackgroundLayer.VIDEO) ? skin.BackgroundVideo : null;
    }

    /// <summary>
    /// Opens the video that will play in <paramref name="attempt"/> while the scene still changes
    /// </summary>
    public static void PrepareVideo(Attempt attempt)
    {
        string mapVideo = mapVideoPath(attempt);

        if (System.IO.File.Exists(mapVideo))
        {
            VideoBackground.Prepare(mapVideo, false);
        }
        else
        {
            VideoBackground.Prepare(skinVideoPath());
        }
    }

    /// <summary>
    /// Leaves the video open for the next attempt at the same map
    /// </summary>
    public void KeepVideo()
    {
        backgroundVideo?.Keep();
        backgroundVideo = null;
        mapVideo?.Keep();
        mapVideo = null;
    }

    /// <summary>
    /// Shows the map's own video far behind the playfield, or else the skin's background picture or video with its
    /// moving shapes
    /// </summary>
    private void applyBackgroundImage()
    {
        stopBackgroundVideo();

        SkinProfile skin = SkinManager.Instance.Skin;

        if (!NotesOnly)
        {
            mapVideo = VideoBackground.Open(mapVideoPath(Attempt), false);
        }

        if (mapVideo == null)
        {
            backgroundVideo = VideoBackground.Open(skinVideoPath());
        }

        if (!NotesOnly)
        {
            VideoBackground.ClosePrepared();
        }

        if (mapVideo == null && !BackgroundEffects.Wanted(skin))
        {
            // Removed right away, not only queued, so the previous game's background never shows with the new one
            backgroundEffects?.GetParent()?.RemoveChild(backgroundEffects);
            backgroundEffects?.QueueFree();
            backgroundEffects = null;
            return;
        }

        if (backgroundEffects == null || !IsInstanceValid(backgroundEffects))
        {
            backgroundEffects = new BackgroundEffects();
            Camera.AddChild(backgroundEffects);
        }

        backgroundEffects.Setup(this, Camera.Fov, GetWindow().Size, backgroundVideo, Renderers[0], mapVideo: mapVideo);
        updateBackgroundVideo();
    }

    private void updateBackgroundVideo()
    {
        backgroundVideo?.Update();

        if (mapVideo == null || Attempt == null)
        {
            return;
        }

        // Where the song is, which the offsets move against the notes
        double time = (Attempt.Progress - Attempt.AudioOffset) / 1000;
        double fade = map_video_fade * Speed;
        double opacity = Math.Min(1 + time / fade, 1 - (time - mapVideo.Length) / fade);

        mapVideo.Update(time);
        backgroundEffects.ShowMapVideo(1 - (float)SettingsManager.Instance.Settings.VideoDim.Value / 100, (float)Math.Clamp(opacity, 0, 1));
    }

    private void stopBackgroundVideo()
    {
        backgroundVideo?.Dispose();
        backgroundVideo = null;
        mapVideo?.Dispose();
        mapVideo = null;
    }

    public override void _ExitTree()
    {
        stopBackgroundVideo();
    }

    public override void _Process(double delta)
    {
        updateBackgroundVideo();

        if (Attempt != null)
        {
            hudSkin.UpdatePanelExtras(Attempt.Counter.Grade(), (int)Attempt.Pauses);
        }

        hudSkin.Update();

        // more reliable
        ulong now = Time.GetTicksUsec();
        delta = (now - lastFrame) / 1000000;
        lastFrame = now;

        // Streamer playfield offset, shifts the rendered view without touching input
        var displaySettings = SettingsManager.Instance.Settings;
        Camera.HOffset = -(float)displaySettings.PlayfieldOffsetX.Value;
        Camera.VOffset = -(float)displaySettings.PlayfieldOffsetY.Value;

        fovKick = fovKick < 0.01 ? 0 : fovKick * Math.Exp(-fov_kick_fade * delta);

        if (settings != null)
        {
            Camera.Fov = (float)(settings.FoV - fovKick);
        }

        if (!Playing)
        {
            // a stop queued outside this method (e.g. a replay seek past the death point) still has to run
            if (StopQueued && Attempt != null)
            {
                StopQueued = false;
                Stop();
            }

            return;
        }
        if (firstFrame)
        {
            firstFrame = false;
            return;
        }

        // After a death the game slows to a stop, then ends
        double pace = 1;

        if (dyingFor >= 0)
        {
            dyingFor += delta;
            pace = Math.Max(0, 1 - dyingFor / death_slowdown_seconds);

            if (pace <= 0)
            {
                dyingFor = -1;
                QueueStop();
            }
        }

        Attempt.Progress += delta * 1000 * SongSpeed * pace;

        // De-sync corrector

        if (Attempt.Progress > 0 && Attempt.Progress < Attempt.Length && !Attempt.Stopped)
        {
            double audioDelay =
                Attempt.Progress
                - Attempt.AudioOffset
                - (1000 * (SoundManager.Song.GetPlaybackPosition() + AudioServer.GetTimeSinceLastMix() * PlaybackSpeed));

            // if de-sync is over 40 milliseconds, then slightly adjust the speed of the song until under 40 milliseconds
            if (dyingFor >= 0)
            {
                SoundManager.Song.PitchScale = (float)Math.Max(0.01, SongSpeed * pace);
            }
            else if (Math.Abs(audioDelay / SongSpeed) > Math.Max(40, delta * 1000))
            {
                SoundManager.Song.PitchScale = (float)Math.Clamp(SongSpeed + audioDelay / 1000, Math.Max(0.01, SongSpeed - 0.5), SongSpeed + 0.5);
            }
            else if (Math.Abs(SoundManager.Song.PitchScale - SongSpeed) > Mathf.Epsilon)
            {
                SoundManager.Song.PitchScale = (float)SongSpeed;
            }
        }

        // Save replay frame

        if (autoplayEnabled)
        {
            Game.Instance.CursorManager.UpdateAutoplayCursor(autoplayHandler.GetCursorPosition(Attempt.Progress));
            processAutoplayHits();
        }

        // if not paused & record replays on & not a temporary map & time from now and last replay frame was 60 frames apart
        if (!autoplayEnabled && !Attempt.Stopped && settings.RecordReplays && !Attempt.Map.Ephemeral && now - Attempt.LastReplayFrame >= 1000000 / 60)
        {
            if (
                Attempt.ReplayFrames.Count == 0
                || (Attempt.ReplayFrames[^1][1..2] != new float[] { Attempt.CursorPosition.X, Attempt.CursorPosition.Y })
            )
            {
                Attempt.LastReplayFrame = now;
                Attempt.ReplayFrames.Add([(float)Attempt.Progress, Attempt.CursorPosition.X, Attempt.CursorPosition.Y]);
            }
        }

        // Song state check

        if (Attempt.Map.AudioBuffer != null)
        {
            double offsetProgress = Attempt.Progress - Attempt.AudioOffset;
            double songEnd = SoundManager.Song.Stream.GetLength() * 1000;

            if (!SoundManager.Song.Playing && offsetProgress >= 0 && offsetProgress < songEnd)
            {
                SoundManager.Song.Play((float)offsetProgress / 1000f);
            }
            else if (SoundManager.Song.Playing && offsetProgress >= songEnd)
            {
                SoundManager.Song.Stop();
            }
        }

        // Skip check

        int passedNotes = ObjectIndicesStart[typeof(Note)];
        int nextNoteMillisecond = passedNotes >= Attempt.Map.Notes.Length ? int.MaxValue : Attempt.Map.Notes[passedNotes].Millisecond;

        if (nextNoteMillisecond - Attempt.Progress >= Constants.BREAK_TIME * Speed)
        {
            int lastNoteMillisecond = passedNotes > 0 ? Attempt.Map.Notes[passedNotes - 1].Millisecond : 0;
            int skipWindow = nextNoteMillisecond - Constants.BREAK_TIME - lastNoteMillisecond;

            // only allow skipping if i'm gonna allow it for at least 1 second
            if (skipWindow >= 1000 * Speed)
            {
                if (!Attempt.CanSkip)
                {
                    Attempt.CanSkip = true;
                    EmitSignal(SignalName.SkipAvailable, Attempt);
                }
            }
        }
        else
        {
            Attempt.CanSkip = false;
        }

        // Object processing

        ProcessObjects();
        RenderObjects(delta);

        if (StopQueued || Attempt.Progress >= Attempt.Length && !Attempt.IsReplay)
        {
            StopQueued = false;
            Stop();
        }
    }

    public void ProcessObjects()
    {
        foreach (var entry in Attempt.Objects)
        {
            var type = entry.Key;
            var objects = entry.Value;

            // hopefully no more than 2^31
            int startIndex = ObjectIndicesStart[type];

            ObjectIndicesEnd[type] = objects.Count;

            for (int i = startIndex; i < objects.Count; i++)
            {
                var obj = objects[i];

                if (obj.DoProcess(this))
                {
                    obj.Process(this);
                }
                else
                {
                    // don't waste time iterating over objects past the approach time
                    if (obj.Millisecond > Attempt.Progress + settings.ApproachTime * 1000 * Speed / Attempt.SlowestApproach)
                    {
                        ObjectIndicesEnd[type] = Math.Max(obj.Index, ObjectIndicesStart[type]);
                        break;
                    }

                    if (obj.Index == ObjectIndicesStart[type] && obj.Millisecond < Math.Max(Attempt.Progress, Attempt.StartFrom))
                    {
                        ObjectIndicesStart[type]++;
                    }
                }
            }
        }
    }

    public void RenderObjects(double delta)
    {
        foreach (var renderer in Renderers)
        {
            renderer.Process(delta, Attempt);
        }
    }

    private void processAutoplayHits()
    {
        if (!autoplayEnabled || Attempt.IsReplay || !Attempt.Objects.TryGetValue(typeof(Note), out var objects))
        {
            return;
        }

        int startIndex = ObjectIndicesStart[typeof(Note)];

        for (int i = startIndex; i < objects.Count; i++)
        {
            Note note = (Note)objects[i];

            if (note.Millisecond > Attempt.Progress)
            {
                break;
            }

            if (note.Millisecond < Attempt.StartFrom || note.LastResult != HitResult.None)
            {
                continue;
            }

            note.Hittable = true;

            try
            {
                hitResultProgressOverride = note.Millisecond;
                note.Hit(this);
            }
            finally
            {
                hitResultProgressOverride = null;
            }
        }
    }

    public void Play()
    {
        if (Attempt == null)
            return;

        Map = Attempt.Map;
        Speed = Attempt.Speed;
        PlaybackSpeed = 1;
        dyingFor = -1;
        fovKick = 0;

        ObjectIndicesStart = [];
        ObjectIndicesEnd = [];

        foreach (var entry in Attempt.Objects)
        {
            ObjectIndicesStart[entry.Key] = (int)Attempt.FirstNote;
            ObjectIndicesEnd[entry.Key] = entry.Value.Count;
        }
        noteTimestamps = [.. Attempt.Objects[typeof(Note)].Select(note => (double)note.Millisecond)];

        if (!NotesOnly)
        {
            HudManager.Init();
            Attempt.TimeStarted = Time.GetTicksUsec();

            if (!eventsConnected)
            {
                eventsConnected = true;
                HitResultChanged += onHitResultChanged;
            }

            EmitSignal(SignalName.AttemptStatsUpdated, Attempt);
        }

        settings = Attempt.IsReplay ? Attempt.Replays[0].Settings : SettingsManager.Instance.Settings;

        QuadMesh leftPanelMesh = (QuadMesh)PanelLeft.Mesh;
        gridOriginalSize = gridMesh.Size;

        var windowSize = DisplayServer.WindowGetSize();

        double panelSectionHeight = 2 * (PanelLeft.Position.Z - Camera.Position.Z) * Math.Tan((double)settings.FoV * Math.PI / 180 / 2);
        double panelSectionWidth = (double)windowSize.X / windowSize.Y * panelSectionHeight;

        double gridSectionHeight = 2 * (Grid.Position.Z - Camera.Position.Z) * Math.Tan((double)settings.FoV * Math.PI / 180 / 2);
        double gridSectionWidth = (double)windowSize.X / windowSize.Y * gridSectionHeight;

        double panelOffsetPerc =
            (PanelLeft.Position.X + leftPanelMesh.Size.X / 2) / panelSectionWidth - (Grid.Position.X - gridMesh.Size.X / 2) / gridSectionWidth;

        foreach (var mod in Attempt.Modifiers)
        {
            mod.Active = false;

            if (mod is IMapModifier || mod is IObjectRenderModifier<Note> || mod is IHudObjectModifier)
            {
                mod.Activate(Attempt);
                HudManager.DisplayModifier(mod);

                if (mod is IMapModifier mapMod)
                {
                    mapMod.ModifyMap(Attempt.Map, Attempt);
                }

                if (mod is IHudObjectModifier meshMod)
                {
                    meshMod.ModifyGrid(Grid);
                }
            }
        }

        double offsetPerc =
            (PanelLeft.Position.X + leftPanelMesh.Size.X / 2) / panelSectionWidth - (Grid.Position.X - gridMesh.Size.X / 2) / gridSectionWidth;
        panelOffset = (panelOffsetPerc - offsetPerc) * panelSectionWidth;

        // this assumes right panel has the same gap as the left just in the opposite direction
        PanelLeft.Translate(new Vector3((float)panelOffset, 0, 0));
        PanelRight.Translate(new Vector3(-(float)panelOffset, 0, 0));

        prepareNotes();

        autoplayEnabled = Attempt.Modifiers.Any(mod => mod is AutoplayModifier) && !Attempt.IsReplay;

        if (autoplayEnabled)
        {
            foreach (var mod in Attempt.Modifiers.Where(mod => mod is AutoplayModifier))
            {
                mod.Activate(Attempt);

                if (!NotesOnly)
                {
                    HudManager.DisplayModifier(mod);
                }
            }

            autoplayHandler = new(Attempt);
        }
        else
        {
            autoplayHandler = null;
        }
        Camera.Fov = (float)(double)settings.FoV;
        applyBackgroundImage();
        hudSkin.Apply();
        applySkinEffects();

        // temp until skinning support
        (Renderers[0] as NoteRenderer)
            .NoteMultiMesh
            .Multimesh
            .Mesh = SkinManager.Instance.Skin.NoteMesh;

        // same profile as culling and FoV, so replays render with the recorded approach settings
        foreach (var renderer in Renderers)
        {
            renderer.Setup(settings, SkinManager.Instance.Skin);
        }

        SoundManager.BeginGameplayScope(Attempt.Map);
        SoundManager.UpdateVolume();
        Discord.Playing(Attempt);

        if (Attempt.Map.AudioBuffer != null)
        {
            SoundManager.Song.Stream = util.Audio.LoadStream(Attempt.Map.AudioBuffer);
            SoundManager.Song.PitchScale = (float)Speed;
            Attempt.Length = Math.Max(Attempt.Length, 1000 * (SoundManager.Song.Stream?.GetLength() ?? 0));
        }

        if (Attempt.IsReplay)
        {
            for (int i = 0; i < Attempt.Replays.Length; i++)
            {
                Attempt.Replays[i].FrameIndex = 0;
            }
        }

        Playing = true;
        firstFrame = true;

        Logger.Log($"Playing map {Attempt.Map.Name}");
    }

    /// <summary>
    /// Sets what each note needs to be shown: the map's approach speeds and the part of the beat
    /// </summary>
    private void prepareNotes()
    {
        Attempt.SlowestApproach = 1;

        if (Attempt.Settings.MapApproachSpeeds)
        {
            MapTiming.ApplyApproachSpeeds(Attempt.Map);
            Attempt.SlowestApproach = Attempt.Map.Notes.Select(note => (double)note.ApproachSpeed).Append(1).Min();
        }

        if (Attempt.Settings.SnapColors)
        {
            MapTiming.FindSnaps(Attempt.Map.Notes, MapTiming.Bpm(Attempt.Map));
        }
    }

    /// <summary>
    /// A press of the mouse button or a click key. Clicks the first note under the cursor that can be hit now or within
    /// the hit window, so clicking slightly early works too, with the notes that come at the same time.
    /// </summary>
    public void Click()
    {
        if (!Playing || Attempt.IsReplay)
        {
            return;
        }

        int? time = null;

        for (int i = ObjectIndicesStart[typeof(Note)]; i < Attempt.Map.Notes.Length; i++)
        {
            Note note = Attempt.Map.Notes[i];

            if (note.Millisecond > Attempt.Progress + note.HitWindow * Speed || (time != null && note.Millisecond != time))
            {
                break;
            }

            if (note.NeedsClick && !note.Clicked && note.LastResult == HitResult.None && note.CheckHitResult(Attempt) == HitResult.Hit)
            {
                note.Clicked = true;
                time = note.Millisecond;
            }
        }
    }

    public void Pause(bool? pause = null)
    {
        Playing = pause ?? !Playing;

        if (!Playing && Attempt != null && !Attempt.Stopped)
        {
            Attempt.Pauses++;
        }

        SoundManager.Song.PitchScale = (float)SongSpeed;
        SoundManager.Song.StreamPaused = !Playing;

        if (Playing)
        {
            syncSongPosition();
        }
    }

    /// <summary>
    /// Plays a replay slower or faster. Notes look the same, only their movement changes speed.
    /// </summary>
    public void SetPlaybackSpeed(double speed)
    {
        if (Attempt?.IsReplay != true)
        {
            return;
        }

        PlaybackSpeed = speed;
        SoundManager.Song.PitchScale = (float)SongSpeed;
    }

    public void Skip()
    {
        if (Attempt.CanSkip)
        {
            Attempt.ReplaySkips.Add((float)Attempt.Progress);

            int passedNotes = ObjectIndicesStart[typeof(Note)];

            if (passedNotes >= Attempt.Map.Notes.Length)
            {
                Stop();
            }
            else
            {
                // turn AT to ms and multiply by 1.5x; never seek backwards
                Seek(Math.Max(Attempt.Progress, Attempt.Map.Notes[passedNotes].Millisecond - settings.ApproachTime * 1500 * Speed));
            }
        }
    }

    public void Seek(double ms)
    {
        Attempt.Progress = ms;
        autoplayHandler?.Reset(Attempt.Progress);

        foreach (var entry in Attempt.Objects)
        {
            ObjectIndicesStart[entry.Key] = util.Misc.BinarySearch(noteTimestamps, ms) + 1;
            ObjectIndicesEnd[entry.Key] = entry.Value.Count;
        }

        ProcessObjects();
        RenderObjects(0);

        syncSongPosition();

        // Discord.Client.UpdateEndTime(DateTime.UtcNow.AddSeconds((Time.GetUnixTimeFromSystem() + (Attempt.Map.Length - Attempt.Progress) / 1000 / Speed)));
    }

    public void Fail()
    {
        if (Attempt.Alive)
        {
            SoundManager.FailSound.Play();
        }

        if (!Attempt.IsReplay)
        {
            Attempt.Alive = false;
            Attempt.Qualifies = false;

            if (Attempt.DeathTime == -1)
            {
                Attempt.DeathTime = Math.Max(0, Attempt.Progress);
            }
        }
    }

    public void GiveUp()
    {
        Fail();
        Stop();
    }

    public void QueueStop()
    {
        if (!Playing)
        {
            return;
        }

        Playing = false;
        StopQueued = true;
    }

    public void Stop(bool results = true)
    {
        if (Attempt.Stopped)
        {
            return;
        }

        // give objects a last chance
        ProcessObjects();

        Playing = false;
        StopQueued = false;
        dyingFor = -1;
        Attempt.Stopped = true;
        stopBackgroundVideo();

        resetHudItems();

        if (eventsConnected)
        {
            eventsConnected = false;
            HitResultChanged -= onHitResultChanged;
        }

        // dont want an infinite dependency loop so im just going to do this -fog
        if (!autoplayEnabled && !Attempt.IsReplay && Game.Instance.ReplayManager.CurrentMode == ReplayManager.Mode.RECORD)
        {
            try
            {
                Game.Instance.ReplayManager.SaveReplay(Attempt);
            }
            catch (Exception exception)
            {
                // The run still has to end: the attempt already counts as stopped, so nothing would try again
                Logger.Error(exception);
                _ = ToastNotification.Notify("Could not save the replay", 2);
            }
        }

        if (!Attempt.IsReplay && !autoplayEnabled && !Rhythia.TempMode)
        {
            Stats.Instance.GamePlaytime += (Time.GetTicksUsec() - Attempt.TimeStarted) / 1000000;
            Stats.Instance.TotalDistance += (ulong)Attempt.DistanceMM;

            if (Attempt.StartFrom == 0 && !autoplayEnabled && (Attempt.Alive || Attempt.Settings.SaveFailedScores))
            {
                Dictionary<string, bool> mods = [];

                foreach (var mod in Attempt.Modifiers)
                {
                    mods[mod.Name] = true;
                }

                try
                {
                    Leaderboard.AddScore(
                        Attempt.Map.Name,
                        [.. Attempt.Map.Notes.Select(note => note.Millisecond)],
                        new(
                            Attempt.ID,
                            "You",
                            Attempt.Qualifies,
                            Attempt.Score,
                            Attempt.Accuracy,
                            Time.GetUnixTimeFromSystem(),
                            Attempt.Progress,
                            Attempt.Map.Length,
                            Speed,
                            mods,
                            Attempt.FinalGrade
                        )
                    );
                }
                catch (Exception exception)
                {
                    Logger.Error(exception);
                    _ = ToastNotification.Notify("Could not save the score", 2);
                }

                if (Attempt.Qualifies)
                {
                    Stats.Instance.Passes++;

                    if (Attempt.Accuracy == 100)
                    {
                        Stats.Instance.FullCombos++;
                    }

                    Stats.Instance.AddScore(Attempt.Score);

                    // running mean over passes (Passes already counts this one)
                    Stats.Instance.AverageAccuracy += (Attempt.Accuracy - Stats.Instance.AverageAccuracy) / Stats.Instance.Passes;
                }
            }

            Stats.Instance.ForceUpdate();
        }

        if (results)
        {
            SceneManager.Load("res://scenes/results.tscn");
        }
    }

    private void onHitResultChanged(int noteIndex, HitResult hitResult)
    {
        double judgmentProgress = hitResultProgressOverride ?? Attempt.Progress;
        float lateness = Attempt.IsReplay
            ? Attempt.HitsInfo[noteIndex]
            : (float)(((int)judgmentProgress - Attempt.Map.Notes[noteIndex].Millisecond) / Speed);

        switch (hitResult)
        {
            case HitResult.Hit:
                HitTiming timing = Scoring.Judge(lateness);
                double points = Attempt.Counter.Hit(timing);
                Attempt.LastHitColour = NoteColor(Attempt.Map.Notes[noteIndex]);
                fovKick = Attempt.Settings.FovKick;
                NoteHit?.Invoke(noteIndex, points, timing);

                if (!Attempt.IsReplay)
                {
                    if (!autoplayEnabled)
                    {
                        Stats.Instance.NotesHit++;
                        if (Attempt.Combo > Stats.Instance.HighestCombo)
                            Stats.Instance.HighestCombo = Attempt.Combo;
                    }

                    Attempt.HitsInfo[noteIndex] = lateness;
                }

                break;
            case HitResult.Miss:
                Attempt.Counter.Miss();

                if (!Attempt.IsReplay)
                {
                    if (!autoplayEnabled)
                    {
                        Stats.Instance.NotesMissed++;
                    }

                    Attempt.HitsInfo[noteIndex] = -1;
                }

                break;
            default:
                break;
        }

        if (hitResult != HitResult.None)
        {
            bool hit = hitResult == HitResult.Hit;

            updateHealth(hit);

            if (!Attempt.IsReplay && Attempt.Health <= 0 && Attempt.Alive)
            {
                if (Attempt.Settings.AutoRestartOnDeath && checkFail(hit, Attempt.Health))
                {
                    // finish the attempt like a normal fail (saves the replay, adds stats) without showing results
                    Fail();
                    Stop(false);

                    Results.Replay();
                }
                else
                {
                    Fail();
                }
            }

            bool failed = checkFail(hit, Attempt.Health);

            // No Fail starts over with full health, so every further death counts once
            if (Attempt.Health <= 0 && !failed)
            {
                Attempt.Deaths.Add(Attempt.Map.Notes[noteIndex].Millisecond);
                Attempt.Health = 100;
                Attempt.HealthStep = 15;
                HudManager.ShowDeaths(Attempt.Deaths.Count);
            }

            if (!Attempt.Settings.AutoRestartOnDeath && failed)
            {
                if (Attempt.Settings.DeathSlowdown && !Attempt.IsReplay && Playing)
                {
                    dyingFor = Math.Max(dyingFor, 0);
                }
                else
                {
                    QueueStop();
                }
            }
        }

        EmitSignal(SignalName.AttemptStatsUpdated, Attempt);
    }

    private void updateHealth(bool hit)
    {
        // Sudden Death and Perfection drain all health at once so the usual fail flow (fail sound, auto restart, results) applies
        if (
            !hit
            && Attempt.Modifiers.FirstOrDefault(mod => mod is SuddenDeathModifier || mod is PerfectionModifier && PerfectionModifier.IsLost(Attempt))
                is Modifier suddenDeath
        )
        {
            Attempt.Health = 0;

            if (!suddenDeath.Active)
            {
                suddenDeath.Activate(Attempt);
                HudManager.DisplayModifier(suddenDeath);
            }

            return;
        }

        if (Attempt.HasHealthModifier)
        {
            foreach (var mod in Attempt.Modifiers.Where(mod => mod is IHealthModifier))
            {
                Attempt.Health = (mod as IHealthModifier).ApplyHealthResult(hit, Attempt.Health);

                if (!mod.Active)
                {
                    mod.Activate(Attempt);
                    HudManager.DisplayModifier(mod);
                }
            }
        }
        else
        {
            if (hit)
            {
                Attempt.HealthStep = Math.Max(Attempt.HealthStep / 1.45, 15);
                Attempt.Health = Math.Min(100, Attempt.Health + Attempt.HealthStep / 1.75);
            }
            else
            {
                Attempt.Health = Math.Max(0, Attempt.Health - Attempt.HealthStep);
                Attempt.HealthStep = Math.Min(Attempt.HealthStep * 1.2, 100);
            }
        }
    }

    /// <summary>
    /// The color a note has in this game
    /// </summary>
    public Color NoteColor(Note note)
    {
        if (note.Snap > 0 && Attempt.Settings.SnapColors)
        {
            return MapTiming.SnapColor(note.Snap);
        }

        Color[] colors = SkinManager.Instance.Skin.NoteColors;

        return colors[note.Index % colors.Length];
    }

    private bool checkFail(bool hit, double health)
    {
        bool defaultFail = health <= 0;
        bool? fail = null;

        foreach (var mod in Attempt.Modifiers)
        {
            if (mod is IFailModifier failMod)
            {
                fail = failMod.CheckFailCondition(hit, health);

                if (fail != defaultFail && !mod.Active)
                {
                    mod.Activate(Attempt);
                    HudManager.DisplayModifier(mod);
                }

                if (fail == true)
                {
                    break;
                }
            }
        }

        return fail ?? defaultFail;
    }

    private void syncSongPosition()
    {
        if (Attempt.Map.AudioBuffer != null)
        {
            double offsetProgress = Attempt.Progress - Attempt.AudioOffset;

            // still in the lead-in: the song state check in _Process starts the song once this reaches 0
            // (stopped unconditionally, a paused stream may not report Playing)
            if (offsetProgress < 0)
            {
                SoundManager.Song.Stop();
                return;
            }

            if (!SoundManager.Song.Playing && Playing)
            {
                SoundManager.Song.Play();
            }

            SoundManager.Song.Seek((float)offsetProgress / 1000);
        }
    }

    /// <summary>
    /// Resets previous hud items' states
    /// </summary>
    private void resetHudItems()
    {
        hudSkin.UndoPanelLayout();

        PanelLeft.Translate(new Vector3(-(float)panelOffset, 0, 0));
        PanelRight.Translate(new Vector3((float)panelOffset, 0, 0));
        gridMesh.Size = gridOriginalSize;
        gridGuidesMesh.Size = gridOriginalSize;

        foreach (IHudObjectModifier mod in Attempt.Modifiers.Where(mod => mod is IHudObjectModifier))
        {
            mod.ResetGrid(Grid);
        }
    }
}
