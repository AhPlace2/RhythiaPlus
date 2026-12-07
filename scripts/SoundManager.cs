using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using util;

public partial class SoundManager : Node, ISkinnable
{
    public enum PlaybackScope
    {
        Silent,
        Preview,
        GameplayResults,
    }

    public static SoundManager Instance;

    public static AudioStreamPlayer HitSound;
    public static AudioStreamPlayer MissSound;
    public static AudioStreamPlayer FailSound;
    public static AudioStreamPlayer Song;
    public static AudioStreamPlayer MenuMusic;

    /// <summary>
    /// Plays song previews (e.g. maps on rhythia.com) without touching the jukebox queue
    /// </summary>
    public static AudioStreamPlayer PreviewPlayer;

    public static bool PreviewPlaying => PreviewPlayer != null && PreviewPlayer.Playing;

    /// <summary>
    /// A preview is loading or playing; the jukebox and menu music stay quiet meanwhile
    /// </summary>
    public static bool PreviewActive => PreviewPlaying || previewLoading;

    private static bool previewLoading = false;

    public static event Action PreviewStopped;

    private static bool songPausedByPreview = false;

    public Action<Map> JukeboxPlayed;

    public event Action JukeboxEmpty;

    public static int[] JukeboxQueue = [];
    public static int JukeboxIndex = 0;
    public static bool JukeboxPaused = false;
    public static ulong LastRewind = 0;
    public static Map Map;
    public static PlaybackScope Scope = PlaybackScope.Silent;

    private static bool volumePopupShown = false;
    private static ulong lastVolumeChange = 0;
    private static bool? jeeping = null; // we're jeeping (last state of a song)
    private static bool menuMusicPausedByUser = false;

    private static bool offsetPopupShown = false;
    private static ulong lastOffsetChange = 0;

    private const string song_bus_name = "Song";
    private static AudioEffectPitchShift songPitchShift;
    private static int songBusIndex = -1;

    /// <summary>
    /// Routes the song through its own bus so a pitch shift can undo the pitch change from playback speed
    /// </summary>
    private static void setupSongBus()
    {
        songBusIndex = AudioServer.GetBusIndex(song_bus_name);

        if (songBusIndex == -1)
        {
            AudioServer.AddBus();
            songBusIndex = AudioServer.BusCount - 1;
            AudioServer.SetBusName(songBusIndex, song_bus_name);
            AudioServer.SetBusSend(songBusIndex, "Master");
        }

        songPitchShift = new AudioEffectPitchShift { PitchScale = 1, Oversampling = 4 };
        AudioServer.AddBusEffect(songBusIndex, songPitchShift);
        AudioServer.SetBusEffectEnabled(songBusIndex, 0, false);
    }

    private static void updatePitchLock()
    {
        if (songPitchShift == null || Song == null)
        {
            return;
        }

        float speed = Song.PitchScale;
        var settings = SettingsManager.Instance.Settings;

        // The pitch from the settings, and with the pitch lock what undoes the speed's
        double pitch = Math.Pow(2, settings.SongPitch / 12) * (settings.PitchLock ? 1 / speed : 1);
        bool enabled = Math.Abs(pitch - 1) > 0.001;

        if (AudioServer.IsBusEffectEnabled(songBusIndex, 0) != enabled)
        {
            AudioServer.SetBusEffectEnabled(songBusIndex, 0, enabled);
        }

        if (enabled)
        {
            songPitchShift.PitchScale = (float)Math.Clamp(pitch, 0.01, 16);
        }
    }

    public override void _Ready()
    {
        Instance = this;

        HitSound = new() { Name = "Hit" };
        MissSound = new() { Name = "Miss" };
        FailSound = new() { Name = "Fail" };
        Song = new() { Name = "Song" };
        MenuMusic = new() { Name = "Menu" };
        PreviewPlayer = new() { Name = "Preview" };

        HitSound.MaxPolyphony = 16;
        MissSound.MaxPolyphony = 16;

        setupSongBus();
        Song.Bus = song_bus_name;

        AddChild(HitSound);
        AddChild(MissSound);
        AddChild(FailSound);
        AddChild(Song);
        AddChild(MenuMusic);
        AddChild(PreviewPlayer);

        PreviewPlayer.Finished += () => StopPreview();

        SkinManager.Instance.Loaded += UpdateSkin;

        UpdateSkin(SkinManager.Instance.Skin);

        Song.Finished += () =>
        {
            if (isScopedPlayback())
            {
                StopScopedSession();
                return;
            }

            switch (SceneManager.Scene.Name)
            {
                case "SceneMenu":
                    if (SettingsManager.Instance.Settings.AutoplayJukebox)
                    {
                        JukeboxIndex++;
                        PlayJukebox(JukeboxIndex);
                    }
                    break;
                case "SceneResults":
                    PlayJukebox(JukeboxIndex); // play skinnable results song here in the future
                    break;
                default:
                    break;
            }
        };

        SettingsManager.Instance.Loaded += UpdateVolume;
        Lobby.Instance.SpeedChanged += (speed) =>
        {
            SoundManager.Song.PitchScale = (float)speed;
        };
        MapManager.Selected.ValueChanged += (_, _) => RefreshMenuMusicPlayback();

        MapManager.MapDeleted += (map) =>
        {
            UpdateJukeboxQueue();

            if (Map != map)
            {
                return;
            }

            if (isScopedPlayback())
            {
                StopScopedSession();
                return;
            }

            if (JukeboxQueue.Length == 0)
            {
                Song.Stop();
                Map = null;
                JukeboxEmpty?.Invoke();
            }
            else
            {
                PlayJukebox(new Random().Next(0, JukeboxQueue.Length));
            }
        };

        UpdateVolume();

        static void start()
        {
            UpdateJukeboxQueue();

            var settings = SettingsManager.Instance.Settings;

            if (!settings.AutoplayJukebox)
            {
                StopScopedSession();
            }
            else if (MapManager.Maps.Find(map => map.Name == settings.StartupSong.Value) is Map map)
            {
                PlayJukebox(map);
            }
            else
            {
                PlayJukebox(new Random().Next(0, JukeboxQueue.Length));
            }
        }

        if (MapManager.Initialized)
        {
            start();
            printSongPlaybackState();
            return;
        }

        MapManager.MapsInitialized += _ => start();

        RefreshMenuMusicPlayback();
        printSongPlaybackState();
    }

    public override void _Process(double delta)
    {
        // Anything that starts the song again (jukebox buttons, selecting a map, starting a game) ends the preview
        if (PreviewActive && Song.Playing && !Song.StreamPaused)
        {
            songPausedByPreview = false;
            StopPreview();
        }
        else if (PreviewActive && SceneManager.Scene is not MainMenu)
        {
            StopPreview();
        }

        updatePitchLock();
        RefreshMenuMusicPlayback();
        printSongPlaybackState();

        if (volumePopupShown && Time.GetTicksMsec() - lastVolumeChange >= 1000)
        {
            volumePopupShown = false;

            Tween tween = SceneManager.VolumePanel.CreateTween().SetTrans(Tween.TransitionType.Quad).SetParallel();
            tween.TweenProperty(SceneManager.VolumePanel, "modulate", Color.FromHtml("ffffff00"), 0.25);
            tween.TweenProperty(SceneManager.VolumePanel.GetNode<Label>("Label"), "anchor_bottom", 1, 0.35);
        }

        if (offsetPopupShown && Time.GetTicksMsec() - lastOffsetChange >= 1000)
        {
            offsetPopupShown = false;

            Tween tween = SceneManager.OffsetPanel.CreateTween().SetTrans(Tween.TransitionType.Quad).SetParallel();
            tween.TweenProperty(SceneManager.OffsetPanel, "modulate", Color.FromHtml("ffffff00"), 0.25);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        var settings = SettingsManager.Instance.Settings;

        if (@event is InputEventMouseButton eventMouseButton && eventMouseButton.Pressed)
        {
            if (
                eventMouseButton.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown
                && adjustHeldSetting(eventMouseButton.ButtonIndex == MouseButton.WheelUp ? 1 : -1)
            )
            {
                return;
            }

            if (
                eventMouseButton.ShiftPressed
                && eventMouseButton.AltPressed
                && (eventMouseButton.ButtonIndex == MouseButton.WheelUp || eventMouseButton.ButtonIndex == MouseButton.WheelDown)
            )
            {
                adjustMapOffset(eventMouseButton.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                return;
            }

            if (
                (eventMouseButton.CtrlPressed || eventMouseButton.AltPressed)
                && (eventMouseButton.ButtonIndex == MouseButton.WheelUp || eventMouseButton.ButtonIndex == MouseButton.WheelDown)
            )
            {
                switch (eventMouseButton.ButtonIndex)
                {
                    case MouseButton.WheelUp:
                        settings.VolumeMaster.Value = (float)Mathf.Min(100, Math.Round(settings.VolumeMaster) + 5);
                        break;
                    case MouseButton.WheelDown:
                        settings.VolumeMaster.Value = (float)Mathf.Max(0, Math.Round(settings.VolumeMaster) - 5);
                        break;
                }

                Label label = SceneManager.VolumePanel.GetNode<Label>("Label");
                label.Text = settings.VolumeMaster.Value.ToString(CultureInfo.CurrentCulture);

                Tween tween = SceneManager.VolumePanel.CreateTween().SetTrans(Tween.TransitionType.Quad).SetParallel();
                tween.TweenProperty(SceneManager.VolumePanel, "modulate", Color.FromHtml("ffffffff"), 0.25);
                tween.TweenProperty(SceneManager.VolumePanel.GetNode<ColorRect>("Main"), "anchor_right", settings.VolumeMaster.Value / 100, 0.15);
                tween.TweenProperty(label, "anchor_bottom", 0, 0.15);

                volumePopupShown = true;
                lastVolumeChange = Time.GetTicksMsec();

                UpdateVolume();
            }
            if (
                (eventMouseButton.ShiftPressed)
                && (eventMouseButton.ButtonIndex == MouseButton.WheelUp || eventMouseButton.ButtonIndex == MouseButton.WheelDown)
            )
            {
                switch (eventMouseButton.ButtonIndex)
                {
                    case MouseButton.WheelUp:
                        settings.LocalOffset.Value = Math.Round(settings.LocalOffset) + 1;
                        break;
                    case MouseButton.WheelDown:
                        settings.LocalOffset.Value = Math.Round(settings.LocalOffset) - 1;
                        break;
                }

                ShowValue(I18n.Tr("Local Offset: {0}ms", settings.LocalOffset.Value));
            }
        }
    }

    /// <summary>
    /// Shift+Alt+scroll nudges the offset of the map being played or selected
    /// </summary>
    private static void adjustMapOffset(int step)
    {
        bool inGame = Game.Attempt?.Map != null && SceneManager.Scene is Game;

        // In game, Attempt.Map is a decoded copy without a database id: change it for the live run and save on the library entry
        Map map = inGame ? Game.Attempt.LibraryMap : Lobby.Map;

        if (map == null || map.Ephemeral)
        {
            return;
        }

        map.LocalOffset = Math.Clamp(map.LocalOffset + step, -500, 500);

        // Not MapManager.Update: the map list doesn't show offsets, and rebuilding it or waiting for the disk shows in a song
        Task.Run(() => MapCache.UpdateMap(map));

        if (inGame)
        {
            Game.Attempt.Map.LocalOffset = map.LocalOffset;
        }

        ShowValue(I18n.Tr("Map Offset: {0}ms", map.LocalOffset));
    }

    /// <summary>
    /// Shows a value that was just changed, for a moment
    /// </summary>
    public static void ShowValue(string text)
    {
        SceneManager.OffsetPanel.GetNode<Label>("Label").Text = text;

        Tween tween = SceneManager.OffsetPanel.CreateTween().SetTrans(Tween.TransitionType.Quad).SetParallel();
        tween.TweenProperty(SceneManager.OffsetPanel, "modulate", Color.FromHtml("ffffffff"), 0.25);

        offsetPopupShown = true;
        lastOffsetChange = Time.GetTicksMsec();
    }

    /// <summary>
    /// Scrolling in a game while holding one of the scroll keys changes the sensitivity or the approach
    /// </summary>
    private static bool adjustHeldSetting(int step)
    {
        if (SceneManager.Scene is not Game || Game.Attempt == null || Game.Attempt.IsReplay || SettingsManager.Shown)
        {
            return false;
        }

        var settings = SettingsManager.Instance.Settings;

        static bool held(SettingsItem<string> bind, Key fallback) => Input.IsPhysicalKeyPressed(SettingsProfile.ParseKey(bind, fallback));

        static double moved(SettingsItem<double> item, double value) => Math.Clamp(Math.Round(value, 4), item.Slider.MinValue, item.Slider.MaxValue);

        if (held(settings.KeyScrollSensitivity, Key.S))
        {
            var sensitivity = settings.AbsoluteInput ? settings.AbsoluteSensitivity : settings.Sensitivity;
            sensitivity.Value = moved(sensitivity, sensitivity + step * 0.01);
            ShowValue(I18n.Tr("Sensitivity: {0}", sensitivity.Value.ToString("0.##", CultureInfo.CurrentCulture)));
            return true;
        }

        if (held(settings.KeyScrollApproach, Key.A))
        {
            double time = settings.ApproachDistance / settings.ApproachRate;
            double rate = moved(settings.ApproachRate, settings.ApproachRate + step * 0.5);

            // Stops where the distance can't follow any more
            if (rate * time >= settings.ApproachDistance.Slider.MinValue && rate * time <= settings.ApproachDistance.Slider.MaxValue)
            {
                settings.ApproachRate.Value = rate;
                settings.ApproachDistance.Value = moved(settings.ApproachDistance, rate * time);
            }
        }
        else if (held(settings.KeyScrollDistance, Key.D))
        {
            settings.ApproachDistance.Value = moved(settings.ApproachDistance, settings.ApproachDistance + step * 0.5);
        }
        else
        {
            return false;
        }

        ShowValue(
            I18n.Tr(
                "Approach Rate: {0}  Distance: {1}",
                settings.ApproachRate.Value.ToString("0.##", CultureInfo.CurrentCulture),
                settings.ApproachDistance.Value.ToString("0.##", CultureInfo.CurrentCulture)
            )
        );

        return true;
    }

    private static bool focused = true;

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationApplicationFocusIn)
        {
            focused = what == NotificationApplicationFocusIn;
            UpdateFocus();
        }
    }

    /// <summary>
    /// Mutes everything while another window is used, if the player wants that
    /// </summary>
    public static void UpdateFocus()
    {
        // macOS sends focus changes before the settings are there
        AudioServer.SetBusMute(0, !focused && SettingsManager.Instance?.Settings?.MuteUnfocused.Value == true);
    }

    public static void PlayJukebox(Map map, bool setRichPresence = true)
    {
        if (map == null || Rhythia.TempMode)
        {
            return;
        }

        if (isScopedPlayback())
        {
            StartMapSelectionPlayback(map, setRichPresence);
            return;
        }

        MenuMusic?.Stop();
        menuMusicPausedByUser = false;

        Map = map;

        if (map.AudioBuffer == null)
        {
            JukeboxIndex++;
            PlayJukebox(JukeboxIndex);
            return;
        }

        JukeboxIndex = MapManager.Maps.FindIndex(x => x.Id == map.Id);

        Song.Stream = util.Audio.LoadFromFile($"{MapUtil.ContentFolder(map)}/audio.{map.AudioExt}");
        Song.Play();

        Instance.JukeboxPlayed?.Invoke(map);

        if (setRichPresence)
        {
            Discord.ListeningTo(map);
        }
    }

    public static void PlayJukebox(int index = -1, bool setRichPresence = true)
    {
        if (JukeboxQueue.Length == 0)
        {
            return;
        }

        index = index == -1 ? JukeboxIndex : index;

        if (index >= JukeboxQueue.Length)
        {
            index = 0;
        }
        else if (index < 0)
        {
            index = JukeboxQueue.Length - 1;
        }

        var map = MapManager.GetMapById(JukeboxQueue[index]);

        PlayJukebox(map, setRichPresence);
    }

    public static void StartMapSelectionPlayback(Map map, bool setRichPresence = true)
    {
        if (map == null)
        {
            return;
        }

        Song.Stop();
        Song.StreamPaused = false;
        Song.PitchScale = (float)Lobby.Speed;
        MenuMusic?.Stop();
        menuMusicPausedByUser = false;

        Map = map;
        Scope = PlaybackScope.Preview;

        if (MapManager.Maps != null)
        {
            int mapIndex = MapManager.Maps.FindIndex(x => x.Id == map.Id);
            if (mapIndex >= 0)
            {
                JukeboxIndex = mapIndex;
            }
        }

        Song.Stream = util.Audio.LoadFromFile($"{MapUtil.ContentFolder(map)}/audio.{map.AudioExt}");
        Song.Play(0);

        Instance.JukeboxPlayed?.Invoke(map);

        if (setRichPresence)
        {
            Discord.ListeningTo(map);
        }
    }

    public static void BeginGameplayScope(Map map)
    {
        if (!isScopedPlayback())
        {
            return;
        }

        Map = map;
        Scope = PlaybackScope.GameplayResults;
        MenuMusic?.Stop();
    }

    public static void StopScopedSession()
    {
        Song.Stop();
        Song.StreamPaused = false;
        Map = null;
        Scope = PlaybackScope.Silent;
        Instance.JukeboxEmpty?.Invoke();

        RefreshMenuMusicPlayback();
    }

    public static bool IsJukeboxPaused()
    {
        if (Song != null && Song.StreamPaused)
        {
            return true;
        }

        return menuMusicPausedByUser;
    }

    public static bool ToggleJukeboxPause()
    {
        if (Song != null && (Song.Playing || Song.StreamPaused))
        {
            Song.StreamPaused = !Song.StreamPaused;
            JukeboxPanel.Instance.UpdateMap(Map);
            return Song.StreamPaused;
        }

        if (MenuMusic == null || MenuMusic.Stream == null)
        {
            return false;
        }

        if (!shouldPlayMenuMusic() && !menuMusicPausedByUser)
        {
            return false;
        }

        menuMusicPausedByUser = !menuMusicPausedByUser;

        if (menuMusicPausedByUser)
        {
            MenuMusic.StreamPaused = true;
        }
        else
        {
            if (MenuMusic.StreamPaused)
            {
                MenuMusic.StreamPaused = false;
            }
            else if (!MenuMusic.Playing)
            {
                MenuMusic.Play();
            }
        }

        return menuMusicPausedByUser;
    }

    /// <summary>
    /// Silences the jukebox and menu music while a preview downloads, so the previous song does not keep playing in
    /// between. Ended by <see cref="PlayPreview"/> or <see cref="StopPreview"/>.
    /// </summary>
    public static void LoadingPreview()
    {
        if (PreviewPlayer == null)
        {
            return;
        }

        PreviewPlayer.Stop();
        PreviewPlayer.Stream = null;
        pauseSongForPreview();
        previewLoading = true;

        RefreshMenuMusicPlayback();
    }

    /// <summary>
    /// Plays a song preview, pausing the jukebox and menu music until it stops
    /// </summary>
    public static void PlayPreview(AudioStream stream, double fromSeconds)
    {
        if (PreviewPlayer == null || stream == null)
        {
            return;
        }

        PreviewPlayer.Stop();
        pauseSongForPreview();
        previewLoading = false;

        double length = stream.GetLength();
        float start = length > 0 ? (float)Math.Clamp(fromSeconds, 0, Math.Max(0, length - 1)) : 0;

        PreviewPlayer.Stream = stream;
        PreviewPlayer.VolumeDb = Song.VolumeDb;
        PreviewPlayer.Play(start);

        RefreshMenuMusicPlayback();
    }

    /// <summary>
    /// Stops the song preview and resumes whatever it paused
    /// </summary>
    public static void StopPreview()
    {
        if (PreviewPlayer == null)
        {
            return;
        }

        bool wasActive = PreviewPlayer.Playing || PreviewPlayer.Stream != null || previewLoading;

        PreviewPlayer.Stop();
        PreviewPlayer.Stream = null;
        previewLoading = false;

        if (songPausedByPreview)
        {
            songPausedByPreview = false;
            Song.StreamPaused = false;
        }

        if (wasActive)
        {
            RefreshMenuMusicPlayback();
            PreviewStopped?.Invoke();
        }
    }

    private static void pauseSongForPreview()
    {
        if (Song.Playing && !Song.StreamPaused)
        {
            Song.StreamPaused = true;
            songPausedByPreview = true;
        }
    }

    private static bool isScopedPlayback()
    {
        return !SettingsManager.Instance.Settings.AutoplayJukebox.Value;
    }

    public static float ComputeVolumeDb(float volume, float master, float range)
    {
        if (volume <= 0 || master <= 0)
            return float.NegativeInfinity;
        return (float)(-80 + range * Math.Pow(volume / 100, 0.1) * Math.Pow(master / 100, 0.1));
    }

    public static float ComputeVolumeFromDb(float db, float master, float range)
    {
        if (float.IsNegativeInfinity(db) || master <= 0)
            return 0;
        return (float)Math.Clamp(100 * Math.Pow((db + 80) / (range * Math.Pow(master / 100, 0.1)), 10), 0, 100);
    }

    public static void UpdateVolume()
    {
        var settings = SettingsManager.Instance.Settings;

        Song.VolumeDb = ComputeVolumeDb((float)settings.VolumeMusic.Value, (float)settings.VolumeMaster.Value, 70);
        MenuMusic.VolumeDb = ComputeVolumeDb((float)settings.VolumeMenuMusic.Value, (float)settings.VolumeMaster.Value, 70);
        PreviewPlayer.VolumeDb = Song.VolumeDb;
        HitSound.VolumeDb = ComputeVolumeDb((float)settings.VolumeHitSound.Value, (float)settings.VolumeMaster.Value, 80);
        MissSound.VolumeDb = ComputeVolumeDb((float)settings.VolumeMissSound.Value, (float)settings.VolumeMaster.Value, 80);
        FailSound.VolumeDb = ComputeVolumeDb((float)settings.VolumeSFX.Value, (float)settings.VolumeMaster.Value, 80);
    }

    public static void PlayHitSound()
    {
        if (!isSoundEffectEnabled(SettingsManager.Instance?.Settings.EnableHitSound, HitSound))
        {
            return;
        }

        HitSound.Play();
    }

    public static void PlayMissSound()
    {
        if (!isSoundEffectEnabled(SettingsManager.Instance?.Settings.EnableMissSound, MissSound))
        {
            return;
        }

        MissSound.Play();
    }

    public static void UpdateJukeboxQueue()
    {
        JukeboxQueue = [.. MapManager.Maps.Select(x => x.Id)];
    }

    public void UpdateSkin(SkinProfile skin)
    {
        HitSound.Stream = util.Audio.LoadStream(skin.HitSoundBuffer);
        MissSound.Stream = util.Audio.LoadStream(skin.MissSoundBuffer);
        FailSound.Stream = util.Audio.LoadStream(skin.FailSoundBuffer);
        MenuMusic.Stream = util.Audio.LoadStream(skin.MenuMusicBuffer);

        RefreshMenuMusicPlayback();
    }

    public static void RefreshMenuMusicPlayback()
    {
        if (MenuMusic == null)
        {
            return;
        }

        JukeboxPanel.Instance?.UpdateMap(Map);

        if (PreviewActive)
        {
            if (MenuMusic.Playing)
            {
                MenuMusic.StreamPaused = true;
            }

            return;
        }

        if (menuMusicPausedByUser)
        {
            if (MenuMusic.Playing && !MenuMusic.StreamPaused)
            {
                MenuMusic.StreamPaused = true;
            }

            JukeboxPanel.Instance?.ShowMenuTheme();

            return;
        }

        if (shouldPlayMenuMusic())
        {
            if (MenuMusic.StreamPaused)
            {
                MenuMusic.StreamPaused = false;
            }
            else if (!MenuMusic.Playing)
            {
                MenuMusic.Play();
            }

            JukeboxPanel.Instance?.ShowMenuTheme();
        }
        else if (MenuMusic.Playing || MenuMusic.StreamPaused)
        {
            MenuMusic.Stop();
            MenuMusic.StreamPaused = false;

            if (Map == null)
            {
                JukeboxPanel.Instance?.ClearMap();
            }
        }
    }

    private static bool shouldPlayMenuMusic()
    {
        if (!SettingsManager.Instance.Settings.EnableMenuMusic.Value)
        {
            return false;
        }

        if (MenuMusic.Stream == null)
        {
            return false;
        }

        if (SceneManager.Scene is not MainMenu)
        {
            return false;
        }

        if (Song != null && Song.Playing)
        {
            return false;
        }

        return true;
    }

    private static bool isSoundEffectEnabled(SettingsItem<bool> setting, AudioStreamPlayer player)
    {
        return setting != null && setting.Value && player?.Stream != null;
    }

    private static void printSongPlaybackState()
    {
        bool isSongPlaying = Song != null && Song.Playing;

        if (jeeping == isSongPlaying) // vroom vroom jeep
        {
            return;
        }

        jeeping = isSongPlaying; //jeeps go beep beep
    }
}
