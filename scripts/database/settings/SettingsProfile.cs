using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using util;

public partial class SettingsProfile
{
    #region Gameplay
    /// <summary>
    /// Selected skin for the game
    /// </summary>
    [Order]
    public SettingsItem<string> Skin { get; private set; }

    /// <summary>
    /// Adjusts cursor sensitivity
    /// </summary>
    [Order]
    public SettingsItem<double> Sensitivity { get; private set; }

    /// <summary>
    /// Adjusts cursor sensitivity
    /// </summary>
    [Order]
    public SettingsItem<double> AbsoluteSensitivity { get; private set; }

    /// <summary>
    /// Toggles absolute input
    /// </summary>
    [Order]
    public SettingsItem<bool> AbsoluteInput { get; private set; }

    /// <summary>
    /// Toggles cursor drift
    /// </summary>
    [Order]
    public SettingsItem<bool> CursorDrift { get; private set; }

    /// <summary>
    /// Approach rate of hit objects
    /// </summary>
    [Order]
    public SettingsItem<double> ApproachRate { get; private set; }

    /// <summary>
    /// Approach distance of hit objects
    /// </summary>
    [Order]
    public SettingsItem<double> ApproachDistance { get; private set; }

    /// <summary>
    /// Notes approach faster or slower where the mapper set it (see <see cref="Map.ApproachSpeeds"/>)
    /// </summary>
    [Order]
    public SettingsItem<bool> MapApproachSpeeds { get; private set; }

    /// <summary>
    /// Approach time of hit objects
    /// </summary>
    [Order]
    public SettingsItem<double> ApproachTime { get; private set; }

    /// <summary>
    /// Distance for the hit objects to become fully opaqu
    /// </summary>
    [Order]
    public SettingsItem<double> FadeIn { get; private set; }

    /// <summary>
    /// Controls the fade out distance
    /// </summary>
    [Order]
    public SettingsItem<double> FadeOut { get; private set; }

    /// <summary>
    /// Toggles hit object pushback
    /// </summary>
    [Order]
    public SettingsItem<bool> Pushback { get; private set; }

    /// <summary>
    /// Adjusts the camera parallax
    /// </summary>
    [Order]
    public SettingsItem<double> CameraParallax { get; private set; }

    /// <summary>
    /// Moves the playfield horizontally on screen, e.g. to make room for a stream overlay
    /// </summary>
    [Order]
    public SettingsItem<double> PlayfieldOffsetX { get; private set; }

    /// <summary>
    /// Moves the playfield vertically on screen
    /// </summary>
    [Order]
    public SettingsItem<double> PlayfieldOffsetY { get; private set; }

    /// <summary>
    /// Adjusts the HUD parallax
    /// </summary>
    [Order]
    public SettingsItem<double> HUDParallax { get; private set; }

    // /// <summary>
    // /// space to pause toggle
    // /// </summary>
    // [Order]
    // public SettingsItem<bool> SpaceToPause { get; private set; }

    /// <summary>
    /// Adjusts the Field of View
    /// </summary>
    [Order]
    public SettingsItem<double> FoV { get; private set; }

    /// <summary>
    /// Degrees the view zooms in for a moment with every hit
    /// </summary>
    [Order]
    public SettingsItem<double> FovKick { get; private set; }

    /// <summary>
    /// Auto restarts on death
    /// </summary>
    [Order]
    public SettingsItem<bool> AutoRestartOnDeath { get; private set; }

    /// <summary>
    /// On death the song slows down to a stop before the results
    /// </summary>
    [Order]
    public SettingsItem<bool> DeathSlowdown { get; private set; }

    /// <summary>
    /// Seconds counted down after resuming a paused game
    /// </summary>
    [Order]
    public SettingsItem<double> UnpauseCountdown { get; private set; }

    /// <summary>
    /// The accuracy the Perfection modifier asks for
    /// </summary>
    [Order]
    public SettingsItem<double> PerfectionAccuracy { get; private set; }

    /// <summary>
    /// Failed and quit runs are kept on the leaderboard too
    /// </summary>
    [Order]
    public SettingsItem<bool> SaveFailedScores { get; private set; }

    /// <summary>
    /// Replays start with the analysis overlay shown (H toggles it)
    /// </summary>
    [Order]
    public SettingsItem<bool> ReplayOverlay { get; private set; }

    #endregion

    #region Space

    /// <summary>
    /// Overrides the skin's background space for the menu
    /// </summary>
    [Order]
    public SettingsItem<string> MenuSpace { get; private set; }

    /// <summary>
    /// Overrides the skin's background space for the game
    /// </summary>
    [Order]
    public SettingsItem<string> GameSpace { get; private set; }

    /// <summary>
    /// Sets the default color of the space
    /// </summary>
    [Order]
    public SettingsItem<Color> SpaceColor { get; private set; }

    /// <summary>
    /// Toggles the use of a custom color
    /// </summary>
    [Order]
    public SettingsItem<bool> CustomSpaceColor { get; private set; }

    /// <summary>
    /// Toggles note hit effects for the game space
    /// </summary>
    [Order]
    public SettingsItem<bool> SpaceHitEffects { get; private set; }

    /// <summary>
    /// Toggles certain effects on certain spaces
    /// </summary>
    [Order]
    public SettingsItem<bool> SpaceEffects { get; private set; }

    /// <summary>
    /// How fast the spaces move
    /// </summary>
    [Order]
    public SettingsItem<double> SpaceSpeed { get; private set; }

    /// <summary>
    /// Enables a dark radial fade to help visibility
    /// </summary>
    [Order]
    public SettingsItem<bool> VisibilityAssist { get; private set; }

    /// <summary>
    /// Plays a map's own video behind the notes
    /// </summary>
    [Order]
    public SettingsItem<bool> MapVideos { get; private set; }

    /// <summary>
    /// How much darker a map's own video is shown
    /// </summary>
    [Order]
    public SettingsItem<double> VideoDim { get; private set; }

    #endregion

    #region Notes

    /// <summary>
    /// Overrides the skin's colorset
    /// </summary>
    [Order]
    public SettingsItem<string> NoteColors { get; private set; }

    /// <summary>
    /// Opens the colorset editor
    /// </summary>
    [Order]
    public SettingsItem<Variant> EditColorset { get; private set; }

    /// <summary>
    /// Overrides the skin's note mesh
    /// </summary>
    [Order]
    public SettingsItem<string> NoteMesh { get; private set; }

    /// <summary>
    /// Sets the size of the notes
    /// </summary>
    [Order]
    public SettingsItem<double> NoteSize { get; private set; }

    /// <summary>
    /// Sets the maximum opacity of the notes
    /// </summary>
    [Order]
    public SettingsItem<double> NoteOpacity { get; private set; }

    /// <summary>
    /// Adjusts the note opacity curve, a higher value will make any sort of transparency appear more quickly
    /// </summary>
    [Order]
    public SettingsItem<double> NoteOpacityExponent { get; private set; }

    /// <summary>
    /// Notes fade like the Ghost modifier as they come close, but only to half their opacity
    /// </summary>
    [Order]
    public SettingsItem<bool> HalfGhost { get; private set; }

    /// <summary>
    /// Gives the next note to hit its own color
    /// </summary>
    [Order]
    public SettingsItem<bool> HighlightNextNote { get; private set; }

    /// <summary>
    /// The color of the next note with <see cref="HighlightNextNote"/>
    /// </summary>
    [Order]
    public SettingsItem<Color> NextNoteColor { get; private set; }

    /// <summary>
    /// Notes start in another color and fade to their own
    /// </summary>
    [Order]
    public SettingsItem<bool> ApproachColorFade { get; private set; }

    /// <summary>
    /// The color far notes have with <see cref="ApproachColorFade"/>
    /// </summary>
    [Order]
    public SettingsItem<Color> ApproachColor { get; private set; }

    /// <summary>
    /// Colors notes by the part of the beat they are on (see <see cref="MapTiming"/>)
    /// </summary>
    [Order]
    public SettingsItem<bool> SnapColors { get; private set; }

    /// <summary>
    /// Shows on each note the combo it would give
    /// </summary>
    [Order]
    public SettingsItem<bool> NoteNumbers { get; private set; }

    /// <summary>
    /// A square closes in on the first note and the first one after a break
    /// </summary>
    [Order]
    public SettingsItem<bool> FirstNoteMarker { get; private set; }

    /// <summary>
    /// What a note does when it is hit (see <see cref="HitEffects"/>)
    /// </summary>
    [Order]
    public SettingsItem<string> HitAnimation { get; private set; }

    /// <summary>
    /// What a note does when it is missed (see <see cref="HitEffects"/>)
    /// </summary>
    [Order]
    public SettingsItem<string> MissAnimation { get; private set; }

    #endregion

    #region Cursor

    /// <summary>
    /// Adjusts the cursor scale
    /// </summary>
    [Order]
    public SettingsItem<double> CursorScale { get; private set; }

    /// <summary>
    /// Adjusts the cursor opacity
    /// </summary>
    [Order]
    public SettingsItem<double> CursorOpacity { get; private set; }

    /// <summary>
    /// Degrees to rotate the cursor by every second
    /// </summary>
    [Order]
    public SettingsItem<double> CursorRotation { get; private set; }

    /// <summary>
    /// Toggles a trial for your cursor
    /// </summary>
    [Order]
    public SettingsItem<bool> CursorTrail { get; private set; }

    /// <summary>
    /// Adjusts trail visibility time
    /// </summary>
    [Order]
    public SettingsItem<double> TrailTime { get; private set; }

    /// <summary>
    /// Adjusts the detail for the trail
    /// </summary>
    [Order]
    public SettingsItem<double> TrailDetail { get; private set; }

    /// <summary>
    /// The trail only shows while the cursor moves fast
    /// </summary>
    [Order]
    public SettingsItem<bool> SmartTrail { get; private set; }

    /// <summary>
    /// Uses the skin's cursor instead of the native cursor
    /// </summary>
    [Order]
    public SettingsItem<bool> UseCursorInMenus { get; private set; }

    #endregion

    #region HUD
    /// <summary>
    /// Adjusts the easing when the HP Bar is updated
    /// </summary>
    [Order]
    public SettingsItem<double> HPLerpValue { get; private set; }

    /// <summary>
    /// Toggles Grid Guides
    /// </summary>
    [Order]
    public SettingsItem<bool> GridGuides { get; private set; }

    /// <summary>
    /// Toggles a minimal HUD
    /// </summary>
    [Order]
    public SettingsItem<bool> SimpleHUD { get; private set; }

    /// <summary>
    /// Toggles super minimal HUD
    /// </summary>
    [Order]
    public SettingsItem<bool> SuperSimpleHUD { get; private set; }

    /// <summary>
    /// Moves the Combo Counter to the HUD
    /// </summary>
    [Order]
    public SettingsItem<bool> AltComboCounter { get; private set; }

    /// <summary>
    /// Toggles a popup on a hit
    /// </summary>
    [Order]
    public SettingsItem<bool> HitPopups { get; private set; }

    /// <summary>
    /// Toggles a popup on a miss
    /// </summary>
    [Order]
    public SettingsItem<bool> MissPopups { get; private set; }

    /// <summary>
    /// Expand hud elements when hardrock mod is enabled
    /// </summary>
    [Order]
    public SettingsItem<bool> HrVisualAssist { get; private set; }

    #endregion

    #region Video

    /// <summary>
    /// Changes how the window is displayed
    /// </summary>
    [Order]
    public SettingsItem<string> WindowMode { get; private set; }

    /// <summary>
    /// Locks maximum frames per second
    /// </summary>
    [Order]
    public SettingsItem<bool> LockFPS { get; private set; }

    /// <summary>
    /// Adjusts maximum frames per second
    /// </summary>
    [Order]
    public SettingsItem<int> FPS { get; private set; }

    /// <summary>
    /// Toggles V-Sync when in menus
    /// </summary>
    [Order]
    public SettingsItem<bool> VSyncMenus { get; private set; }

    /// <summary>
    /// Sets the MSAA value in the viewport
    /// </summary>
    [Order]
    public SettingsItem<string> AntiAliasing { get; private set; }

    /// <summary>
    /// The resolution of the 3D picture, in percent of the window
    /// </summary>
    [Order]
    public SettingsItem<double> RenderScale { get; private set; }

    #endregion

    #region Audio

    /// <summary>
    /// Master control for the audio
    /// </summary>
    [Order]
    public SettingsItem<double> VolumeMaster { get; private set; }

    /// <summary>
    /// Audio control for the music
    /// </summary>
    [Order]
    public SettingsItem<double> VolumeMusic { get; private set; }

    /// <summary>
    /// Audio control for sound effects
    /// </summary>
    [Order]
    public SettingsItem<double> VolumeSFX { get; private set; }

    /// <summary>
    /// Audio control for hit sound
    /// </summary>
    [Order]
    public SettingsItem<double> VolumeHitSound { get; private set; }

    /// <summary>
    /// Audio control for miss sound
    /// </summary>
    [Order]
    public SettingsItem<double> VolumeMissSound { get; private set; }

    /// <summary>
    /// Audio control for menu music
    /// </summary>
    [Order]
    public SettingsItem<double> VolumeMenuMusic { get; private set; }

    /// <summary>
    /// Keeps the song's pitch unchanged when playing at a different speed
    /// </summary>
    [Order]
    public SettingsItem<bool> PitchLock { get; private set; }

    /// <summary>
    /// Raises or lowers the pitch of songs, in semitones
    /// </summary>
    [Order]
    public SettingsItem<double> SongPitch { get; private set; }

    /// <summary>
    /// Toggles hit sound to always play
    /// </summary>
    [Order]
    public SettingsItem<bool> AlwaysPlayHitSound { get; private set; }

    /// <summary>
    /// Enables hit sound playback
    /// </summary>
    [Order]
    public SettingsItem<bool> EnableHitSound { get; private set; }

    /// <summary>
    /// Enables miss sound playback
    /// </summary>
    [Order]
    public SettingsItem<bool> EnableMissSound { get; private set; }

    /// <summary>
    /// Picks a custom hit sound file
    /// </summary>
    [Order]
    public SettingsItem<Variant> HitSoundFile { get; private set; }

    /// <summary>
    /// Picks a custom miss sound file
    /// </summary>
    [Order]
    public SettingsItem<Variant> MissSoundFile { get; private set; }

    /// <summary>
    /// Enables menu music playback
    /// </summary>
    [Order]
    public SettingsItem<bool> EnableMenuMusic { get; private set; }

    /// <summary>
    /// Automatically plays the jukebox on start
    /// </summary>
    [Order]
    public SettingsItem<bool> AutoplayJukebox { get; private set; }

    /// <summary>
    /// The map whose song plays when the game starts; empty for a random one
    /// </summary>
    [Order]
    public SettingsItem<string> StartupSong { get; private set; }

    /// <summary>
    /// No sound while another window is used
    /// </summary>
    [Order]
    public SettingsItem<bool> MuteUnfocused { get; private set; }

    /// <summary>
    /// The song stays off on the results screen after a failed run
    /// </summary>
    [Order]
    public SettingsItem<bool> StopMusicOnDeath { get; private set; }

    /// <summary>
    /// Adjusts the local audio offset in milliseconds
    /// </summary>
    [Order]
    public SettingsItem<double> LocalOffset { get; private set; }

    #endregion

    #region Other

    [Order]
    /// <summary>
    /// Sets a custom user folder
    /// <summary>
    public SettingsItem<string> SetUserFolderPath { get; private set; }

    [Order]
    /// <summary>
    /// File dialog for the user folder path selection
    /// <summary>
    public SettingsItem<Variant> SetUserFolderDialog { get; private set; }

    [Order]
    /// <summary>
    /// Toggles the framerate counter in the corner
    /// </summary>
    public SettingsItem<bool> DisplayFPS { get; private set; }

    [Order]
    /// <summary>
    /// Changes game's language
    /// </summary>
    public SettingsItem<string> Language { get; private set; }

    /// <summary>
    /// A font from the fonts folder for the menus; "default" for the game's own
    /// </summary>
    [Order]
    public SettingsItem<string> MenuFont { get; private set; }

    [Order]
    /// <summary>
    /// Copies maps, scores and settings from an existing Rhythia install
    /// </summary>
    public SettingsItem<Variant> ImportRhythia { get; private set; }

    /// <summary>
    /// Import settings from previous (nightly) version
    /// </summary>
    public SettingsItem<Variant> ImportNightlyProfile { get; private set; }

    [Order]
    /// <summary>
    /// File dialog for the nightly import
    /// </summary>
    public SettingsItem<Variant> NightlyImportDialog { get; private set; }

    // The parts of the replay analysis overlay, switched in its View menu

    public SettingsItem<bool> ReplayStats { get; private set; }
    public SettingsItem<bool> ReplayTimingBar { get; private set; }
    public SettingsItem<bool> ReplayMissMarks { get; private set; }
    public SettingsItem<bool> ReplayDifficulty { get; private set; }
    public SettingsItem<bool> ReplayHitboxes { get; private set; }
    public SettingsItem<bool> ReplayCursorPath { get; private set; }
    public SettingsItem<bool> ReplayFrameTimes { get; private set; }

    /// <summary>
    /// Last chosen Play menu sort (a <see cref="MapList.SortType"/> name), kept between launches
    /// </summary>
    public SettingsItem<string> MapSort { get; private set; }

    public SettingsItem<bool> MapSortAscending { get; private set; }

    /// <summary>
    /// Last chosen map source in the Browse menu (a <see cref="MapSource"/> name), kept between launches
    /// </summary>
    public SettingsItem<string> BrowseSource { get; private set; }

    [Order]
    /// <summary>
    /// Imports meshes from the nightly folder
    /// </summary>
    public SettingsItem<Variant> ImportNightlyMeshes { get; private set; }

    [Order]
    /// <summary>
    /// Imports colorsets from the nightly folder
    /// </summary>
    public SettingsItem<Variant> ImportNightlyColorsets { get; private set; }

    [Order]
    /// <summary>
    /// Toggles recording for replays
    /// </summary>
    public SettingsItem<bool> RecordReplays { get; private set; }

    /// <summary>
    /// Which recorded replays stay after the next run starts, one of the KEEP values of <see cref="ReplayLibrary"/>
    /// </summary>
    [Order]
    public SettingsItem<string> KeepReplays { get; private set; }

    [Order]
    /// <summary>
    /// When using external editors (for example SSQE), "Start From" and "Speed" will be used from the editor
    /// </summary>
    public SettingsItem<bool> OptionalPlaytestParameters { get; private set; }

    [Order]
    /// <summary>
    /// Hides Notifications, unless they're important
    /// </summary>
    public SettingsItem<bool> HideNotifications { get; private set; }

    [Order]
    /// <summary>
    /// Restarts settings to the game's defaults
    /// </summary>
    public SettingsItem<Variant> ResetToDefaults { get; private set; }

    #endregion

    #region Initializers


    public SettingsProfile()
    {
        #region Gameplay

        Skin = new("default")
        {
            Id = "Skin",
            Title = "Skin",
            Description = "Selected skin for the game",
            Section = SettingsSection.Gameplay,
            ListTranslation = false,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SkinManager.Load();
                }
            },
            Buttons =
            [
                new()
                {
                    Title = "Skin Folder",
                    Description = "Open the skin folder",
                    OnPressed = () =>
                    {
                        OS.ShellOpen($"{Constants.USER_FOLDER}/skins/{SettingsManager.Instance.Settings.Skin.Value}");
                    },
                },
            ],
            List = new("default") { Values = ["default"] },
        };

        Sensitivity = new(0.5f)
        {
            Id = "Sensitivity",
            Title = "Sensitivity",
            Description = "Adjusts cursor sensitivity",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 0.01f,
                MinValue = 0.01f,
                MaxValue = 2.5f,
            },
        };

        AbsoluteSensitivity = new(1.0f)
        {
            Id = "AbsoluteSensitivity",
            Title = "Absolute Sensitivity",
            Description = "Adjusts absolute area scale",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 0.01f,
                MinValue = 0.01f,
                MaxValue = 4.0f,
            },
        };

        AbsoluteInput = new(false)
        {
            Id = "AbsoluteInput",
            Title = "Absolute Input",
            Description = "Toggles absolute inputs",
            Section = SettingsSection.Gameplay,
        };

        ApproachRate = new(30)
        {
            Id = "ApproachRate",
            Title = "Approach Rate",
            Description = "(AR) Approach rate of hit objects, adjusts how fast hit objects come to the playfield (bigger # = faster)",
            Section = SettingsSection.Gameplay,
            UpdateAction = (_, _) => updateApproachTime(),
            Slider = new()
            {
                Step = 0.5f,
                MinValue = 0.5f,
                MaxValue = 100,
            },
        };

        ApproachDistance = new(15)
        {
            Id = "ApproachDistance",
            Title = "Approach Distance",
            Description = "(AD) Approach distance of hit objects, adjusts how far away hit objects spawn (bigger # = further)",
            Section = SettingsSection.Gameplay,
            UpdateAction = (_, _) => updateApproachTime(),
            Slider = new()
            {
                Step = 0.5f,
                MinValue = 0.5f,
                MaxValue = 100,
            },
        };

        ApproachTime = new(default)
        {
            Id = "ApproachTime",
            Title = "Approach Time",
            Description = "Approach time of hit objects",
            Section = SettingsSection.Gameplay,
            Visible = false,
            SaveToDisk = false,
        };

        CursorDrift = new(true)
        {
            Id = "CursorDrift",
            Title = "Cursor Drift",
            Description = "Toggles cursor drift",
            Section = SettingsSection.Gameplay,
        };

        FadeIn = new(10)
        {
            Id = "FadeIn",
            Title = "Fade In",
            Description = "Starting from when hit objects spawn in, the distance required to travel before becoming fully opaque",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        FadeOut = new(75)
        {
            Id = "FadeOut",
            Title = "Fade Out",
            Description = "The transparency of hit objects when going past the playfield",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        Pushback = new(true)
        {
            Id = "Pushback",
            Title = "Pushback",
            Description = "Toggles whether hit objects are visible past the playfield or not",
            Section = SettingsSection.Gameplay,
        };

        CameraParallax = new(0.25f)
        {
            Id = "CameraParallax",
            Title = "Camera Parallax",
            Description = "Adjusts the camera parallax",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 0.05f,
                MinValue = 0,
                MaxValue = 1,
            },
        };

        PlayfieldOffsetX = new(0)
        {
            Id = "PlayfieldOffsetX",
            Title = "Playfield Offset X",
            Description = "Moves the playfield horizontally on screen, e.g. to make room for a stream overlay",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 0.05f,
                MinValue = -3,
                MaxValue = 3,
            },
        };

        PlayfieldOffsetY = new(0)
        {
            Id = "PlayfieldOffsetY",
            Title = "Playfield Offset Y",
            Description = "Moves the playfield vertically on screen",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 0.05f,
                MinValue = -3,
                MaxValue = 3,
            },
        };

        HUDParallax = new(0)
        {
            Id = "HUDParallax",
            Title = "HUD Parallax",
            Description = "(Not implemented) Adjusts the HUD parallax",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 0.05f,
                MinValue = 0,
                MaxValue = 1,
            },
        };

        // SpaceToPause = new(false)
        // {
        //     Id = "SpaceToPause",
        //     Title = "Space to Pause",
        //     Description = "Toggles space to pause during gameplay",
        //     Section = SettingsSection.Gameplay,
        // };

        FoV = new(70)
        {
            Id = "FoV",
            Title = "Field of View",
            Description = "Adjusts the field of view",
            Section = SettingsSection.Gameplay,
            Slider = new()
            {
                Step = 1,
                MinValue = 60,
                MaxValue = 120,
            },
        };

        AutoRestartOnDeath = new(false)
        {
            Id = "AutoRestartOnDeath",
            Title = "Auto Restart On Death",
            Description = "On death, automatically restart the run instead of going to the results screen",
            Section = SettingsSection.Gameplay,
        };

        DeathSlowdown = new(false)
        {
            Id = "DeathSlowdown",
            Title = "Death Slowdown",
            Description = "On death, the song slows down to a stop before the results screen",
            Section = SettingsSection.Gameplay,
        };

        ReplayOverlay = new(true)
        {
            Id = "ReplayOverlay",
            Title = "Replay Overlay",
            Description = "Show the analysis overlay when watching a replay; H toggles it during the replay",
            Section = SettingsSection.Gameplay,
        };

        #endregion

        #region Spaces

        MenuSpace = new("skin")
        {
            Id = "MenuSpace",
            Title = "Menu Space",
            Description = "Overrides the skin's background space for the menu",
            Section = SettingsSection.Spaces,
            ListTranslation = false,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SkinManager.Load();
                }
            },
            List = new("skin")
            {
                Values =
                [
                    "skin",
                    "random",
                    "void",
                    "grid",
                    "squircles",
                    "waves",
                    "galaxy",
                    "tunnel",
                    "circulartunnel",
                    "tritunnel",
                    "vortex",
                    "solid",
                    "relic",
                    "conspiracy",
                ],
            },
        };

        GameSpace = new("skin")
        {
            Id = "GameSpace",
            Title = "Game Space",
            Description = "Overrides the skin's background space for gameplay",
            Section = SettingsSection.Spaces,
            ListTranslation = false,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SkinManager.Load();
                }
            },
            List = new("skin")
            {
                Values =
                [
                    "skin",
                    "void",
                    "grid",
                    "squircles",
                    "waves",
                    "galaxy",
                    "tunnel",
                    "circulartunnel",
                    "tritunnel",
                    "vortex",
                    "solid",
                    "relic",
                    "conspiracy",
                ],
            },
        };

        SpaceColor = new(Color.Color8(0, 0, 0, 0))
        {
            Id = "SpaceColor",
            Title = "Space Color",
            Description = "Changes the color of the space (only when space hit effects is off)",
            Section = SettingsSection.Spaces,
        };

        CustomSpaceColor = new(false)
        {
            Id = "CustomSpaceColor",
            Title = "Custom Space Color",
            Description = "Toggles the use of a custom space color",
            Section = SettingsSection.Spaces,
            UpdateAction = (_, init) =>
            {
                if ((bool)CustomSpaceColor.GetVariant())
                {
                    SpaceHitEffects.SetVariant(false);
                }
            },
        };

        SpaceHitEffects = new(true)
        {
            Id = "SpaceHitEffects",
            Title = "Space Hit Effects",
            Description = "Toggles note hit effects for the game space",
            Section = SettingsSection.Spaces,
        };

        SpaceEffects = new(true)
        {
            Id = "SpaceEffects",
            Title = "Space Effects",
            Description = "Toggles non-hit effects for the game space",
            Section = SettingsSection.Spaces,
        };

        VisibilityAssist = new(false)
        {
            Id = "VisibilityAssist",
            Title = "Visibility Assist",
            Description = "Enables a dark radial fade to help with visibility (impacts performance significantly)",
            Section = SettingsSection.Spaces,
        };

        MapVideos = new(true)
        {
            Id = "MapVideos",
            Title = "Map Videos",
            Description = "Plays a map's own video behind the notes, instead of the skin's background",
            Section = SettingsSection.Spaces,
        };

        VideoDim = new(80)
        {
            Id = "VideoDim",
            Title = "Map Video Dim",
            Description = "Makes map videos darker, so notes are easier to see",
            Section = SettingsSection.Spaces,
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        #endregion

        #region Notes

        NoteColors = new("skin")
        {
            Id = "Colors",
            Title = "Colors",
            Description = "Overrides the skin's colorset",
            Section = SettingsSection.Notes,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SkinManager.Load();
                }
            },
            List = new("skin") { Values = ["skin", "default"] },
        };

        EditColorset = new(default)
        {
            Id = "EditColorset",
            Title = "Colorset Editor",
            Description = "Create or edit a note colorset",
            Section = SettingsSection.Notes,
            Buttons =
            [
                new()
                {
                    Title = "Edit Colorset",
                    Description = "Create or edit a note colorset",
                    OnPressed = ColorsetEditor.Open,
                },
            ],
            SaveToDisk = false,
        };

        NoteMesh = new("skin")
        {
            Id = "NoteMesh",
            Title = "Note Mesh",
            Description = "Overrides the skin's note mesh",
            Section = SettingsSection.Notes,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SkinManager.Load();
                }
            },
            List = new("skin") { Values = getAvailableMeshes() },
        };

        NoteSize = new(0.875f)
        {
            Id = "NoteSize",
            Title = "Note Size",
            Description = "Sets the size of the notes, does not change hitboxes",
            Section = SettingsSection.Notes,
            Slider = new()
            {
                Step = 0.025f,
                MinValue = 0,
                MaxValue = 2,
            },
        };

        NoteOpacity = new(1)
        {
            Id = "NoteOpacity",
            Title = "Note Opacity",
            Description = "Sets the maximum opacity for the notes",
            Section = SettingsSection.Notes,
            Slider = new()
            {
                Step = 0.05f,
                MinValue = 0,
                MaxValue = 1,
            },
        };

        NoteOpacityExponent = new(1.25)
        {
            Id = "NoteOpacityExponent",
            Title = "Note Opacity Exponent",
            Description = "Adjusts the note opacity curve, a higher value will make any sort of transparency appear more quickly",
            Section = SettingsSection.Notes,
            Slider = new()
            {
                Step = 0.05f,
                MinValue = 1,
                MaxValue = 2,
            },
        };

        HalfGhost = new(false)
        {
            Id = "HalfGhost",
            Title = "Half Ghost",
            Description = "Notes fade like the Ghost modifier as they come close, but only to half their opacity",
            Section = SettingsSection.Notes,
        };

        #endregion

        #region Cursor

        CursorScale = new(1)
        {
            Id = "CursorScale",
            Title = "Cursor Scale",
            Description = "Adjusts the cursor scale, does not change hitboxes",
            Section = SettingsSection.Cursor,
            Slider = new()
            {
                Step = 0.025f,
                MinValue = 0,
                MaxValue = 4,
            },
        };

        CursorOpacity = new(1)
        {
            Id = "CursorOpacity",
            Title = "Cursor Opacity",
            Description = "Adjusts the cursor opacity",
            Section = SettingsSection.Cursor,
            Slider = new()
            {
                Step = 0.05f,
                MinValue = 0,
                MaxValue = 1,
            },
        };

        CursorRotation = new(0)
        {
            Id = "CursorRotation",
            Title = "Cursor Rotation",
            Description = "Degrees to rotate the cursor by every second",
            Section = SettingsSection.Cursor,
            Slider = new()
            {
                Step = 1,
                MinValue = -360,
                MaxValue = 360,
            },
        };

        CursorTrail = new(false)
        {
            Id = "CursorTrail",
            Title = "Cursor Trail",
            Description = "Toggles a trail for your cursor",
            Section = SettingsSection.Cursor,
        };

        TrailTime = new(0.05f)
        {
            Id = "TrailTime",
            Title = "Cursor Trail Time",
            Description = "Adjusts trail visibility time",
            Section = SettingsSection.Cursor,
            Slider = new()
            {
                Step = 0.01f,
                MinValue = 0,
                MaxValue = 0.5f,
            },
        };

        TrailDetail = new(100)
        {
            Id = "TrailDetail",
            Title = "Cursor Trail Detail",
            Description = "Adjusts the detail for the trail, a high value may impact performance",
            Section = SettingsSection.Cursor,
            Slider = new()
            {
                Step = 1f,
                MinValue = 0,
                MaxValue = 500,
            },
        };

        UseCursorInMenus = new(false)
        {
            Id = "UseCursorInMenus",
            Title = "Use Cursor in Menus",
            Description = "Uses the skin's cursor instead of the native cursor",
            Section = SettingsSection.Cursor,
        };

        #endregion

        #region HUD

        GridGuides = new(true)
        {
            Id = "GridGuides",
            Title = "Grid Guides",
            Description = "Enables grid guides",
            Section = SettingsSection.HUD,
        };

        HPLerpValue = new(60f)
        {
            Id = "HPLerpValue",
            Title = "HP Bar Easing Value",
            Description = "Adjusts how smooth, or harsh, the HP Bar eases in while it updates",
            Section = SettingsSection.HUD,
            Slider = new()
            {
                Step = 1f,
                MinValue = 10,
                MaxValue = 100,
            },
        };

        #endregion

        #region Video

        SimpleHUD = new(false)
        {
            Id = "SimpleHUD",
            Title = "Simple HUD",
            Description = "Hides the regular left and right panels, and instead displays a simple miss counter on the right",
            Section = SettingsSection.HUD,
        };

        SuperSimpleHUD = new(false)
        {
            Id = "SuperSimpleHUD",
            Title = "Super Simple HUD",
            Description = "Hides health bar, song duration, and song name",
            Section = SettingsSection.HUD,
        };

        AltComboCounter = new(false)
        {
            Id = "AltComboCounter",
            Title = "Alt. Combo Counter",
            Description = "Moves the Combo Counter to the HUD",
            Section = SettingsSection.HUD,
        };

        HitPopups = new(true)
        {
            Id = "HitPopups",
            Title = "Hit Score Popups",
            Description = "Toggles a popup on a hit",
            Section = SettingsSection.HUD,
        };

        MissPopups = new(true)
        {
            Id = "MissPopups",
            Title = "Miss Popups",
            Description = "Toggles a popup on a miss",
            Section = SettingsSection.HUD,
        };

        HrVisualAssist = new(true)
        {
            Id = "HrVisualAssist",
            Title = "Hard Rock Visual Assist",
            Description = "Expands the grid visually when the Hard Rock modifier is enabled",
            Section = SettingsSection.HUD,
        };

        #endregion

        #region Video

        WindowMode = new(nameof(WindowDisplayMode.Fullscreen))
        {
            Id = "WindowMode",
            Title = "Window Mode",
            Description = "Changes how the window is displayed, Borderless may fix some issues with drawing tablets",
            Section = SettingsSection.Video,
            UpdateAction = (_, _) => updateWindowMode(),
            List = new(nameof(WindowDisplayMode.Fullscreen)) { Values = [.. Enum.GetNames<WindowDisplayMode>()] },
        };

        LockFPS = new(false)
        {
            Id = "LockFPS",
            Title = "Lock FPS",
            Description = "Locks maximum frames per second",
            Section = SettingsSection.Video,
            UpdateAction = (value, _) => Engine.MaxFps = value ? FPS.Value : 0,
        };

        FPS = new(240)
        {
            Id = "FPS",
            Title = "FPS",
            Description = "Adjusts maximum frames per second, we recommend this being 2x your refresh rate",
            Section = SettingsSection.Video,
            Slider = new()
            {
                Step = 5,
                MinValue = 30,
                MaxValue = 1000,
            },
            UpdateAction = (value, _) => Engine.MaxFps = LockFPS.Value ? value : 0,
        };

        VSyncMenus = new(true)
        {
            Id = "VSyncMenus",
            Title = "V-Sync in Menus",
            Description = "Toggles V-Sync when in menus",
            Section = SettingsSection.Video,
            UpdateAction = (value, _) =>
            {
                if (SceneManager.Scene is not Game)
                {
                    DisplayServer.WindowSetVsyncMode(value ? DisplayServer.VSyncMode.Adaptive : DisplayServer.VSyncMode.Disabled);
                }
            },
        };

        AntiAliasing = new("Off (roughest)")
        {
            Id = "AntiAliasing",
            Title = "Anti Aliasing",
            Description = "Smoothes edges, at the cost of performance",
            Section = SettingsSection.Video,
            UpdateAction = (value, _) =>
            {
                var root = (Engine.GetMainLoop() as SceneTree)?.Root;
                root?.Msaa3D = value switch
                {
                    "Off (roughest)" => Viewport.Msaa.Disabled,
                    "2x (rough)" => Viewport.Msaa.Msaa2X,
                    "4x (smooth)" => Viewport.Msaa.Msaa4X,
                    "8x (smoothest)" => Viewport.Msaa.Msaa8X,
                    _ => Viewport.Msaa.Disabled,
                };
            },
            List = new("Off (roughest)") { Values = ["Off (roughest)", "2x (rough)", "4x (smooth)", "8x (smoothest)"] },
        };

        #endregion

        #region Audio

        AutoplayJukebox = new(true)
        {
            Id = "AutoplayJukebox",
            Title = "Autoplay Jukebox",
            Description = "Automatically plays the jukebox on start",
            Section = SettingsSection.Audio,
        };

        LocalOffset = new(0)
        {
            Id = "LocalOffset",
            Title = "Local Offset",
            Description = "Adjusts audio offset in milliseconds",
            Section = SettingsSection.Audio,
            Slider = new()
            {
                Step = 1,
                MinValue = -500,
                MaxValue = 500,
            },
        };

        PitchLock = new(false)
        {
            Id = "PitchLock",
            Title = "Pitch Lock",
            Description = "Keeps the song's pitch unchanged when playing at a different speed",
            Section = SettingsSection.Audio,
        };

        AlwaysPlayHitSound = new(false)
        {
            Id = "AlwaysPlayHitSound",
            Title = "Always Play Hit Sound",
            Description = "Toggles hit sound to always play",
            Section = SettingsSection.Audio,
        };

        EnableHitSound = new(true)
        {
            Id = "EnableHitSound",
            Title = "Enable Hit Sound",
            Description = "Enables hit sound playback",
            Section = SettingsSection.Audio,
        };

        EnableMissSound = new(true)
        {
            Id = "EnableMissSound",
            Title = "Enable Miss Sound",
            Description = "Enables miss sound playback",
            Section = SettingsSection.Audio,
        };

        HitSoundFile = soundFileSetting(CustomSounds.HIT);
        MissSoundFile = soundFileSetting(CustomSounds.MISS);

        EnableMenuMusic = new(true)
        {
            Id = "EnableMenuMusic",
            Title = "Enable Menu Music",
            Description = "Enables menu music playback when the menu is quiet",
            Section = SettingsSection.Audio,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SoundManager.RefreshMenuMusicPlayback();
                }
            },
        };

        VolumeMaster = new(50)
        {
            Id = "VolumeMaster",
            Title = "Master Volume",
            Description = "Master volume control for all audio",
            Section = SettingsSection.Audio,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SoundManager.UpdateVolume();
                }
            },
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        VolumeMusic = new(50)
        {
            Id = "VolumeMusic",
            Title = "Music Volume",
            Description = "Audio control for the music",
            Section = SettingsSection.Audio,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SoundManager.UpdateVolume();
                }
            },
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        VolumeSFX = new(50)
        {
            Id = "VolumeSFX",
            Title = "SFX Volume",
            Description = "Audio control for other sound effects",
            Section = SettingsSection.Audio,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SoundManager.UpdateVolume();
                }
            },
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        VolumeHitSound = new(50)
        {
            Id = "VolumeHitSound",
            Title = "Hit Sound Volume",
            Description = "Audio control for hit sound",
            Section = SettingsSection.Audio,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SoundManager.UpdateVolume();
                }
            },
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        VolumeMissSound = new(50)
        {
            Id = "VolumeMissSound",
            Title = "Miss Sound Volume",
            Description = "Audio control for miss sound",
            Section = SettingsSection.Audio,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SoundManager.UpdateVolume();
                }
            },
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        VolumeMenuMusic = new(50)
        {
            Id = "VolumeMenuMusic",
            Title = "Menu Music Volume",
            Description = "Audio control for menu music",
            Section = SettingsSection.Audio,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SoundManager.UpdateVolume();
                }
            },
            Slider = new()
            {
                Step = 1,
                MinValue = 0,
                MaxValue = 100,
            },
        };

        #endregion

        initKeybinds();
        initExtras();

        #region Other

        // The list holds display names, so the default is the name of the first supported language, not its code
        string defaultLanguage = Constants.ALIAS_TO_LANGCODE.First(pair => pair.Value == Constants.SUPPORTED_LANGUAGES[0]).Key;

        Language = new(defaultLanguage)
        {
            Id = "Language",
            Title = "Language",
            Description = "Change the game's language",
            Section = SettingsSection.Other,
            ListTranslation = false,
            UpdateAction = (value, _) =>
            {
                I18n.Locale = Constants.ALIAS_TO_LANGCODE.GetValueOrDefault(value) ?? Constants.SUPPORTED_LANGUAGES[0];
            },
            List = new(defaultLanguage) { Values = Constants.ALIAS_TO_LANGCODE.Keys.ToList() },
        };

        ImportRhythia = new(default)
        {
            Id = "ImportRhythia",
            Title = "Import from Rhythia",
            Description = "Copies maps, scores, replays, skins and settings from an existing Rhythia install. The game restarts once.",
            Section = SettingsSection.Other,
            Buttons =
            [
                new()
                {
                    Title = "Import",
                    Description = "Import from Rhythia and restart",
                    OnPressed = () => RhythiaImport.Offer(),
                },
            ],
            SaveToDisk = false,
        };

        ImportNightlyProfile = new(default)
        {
            Id = "ImportNightlyProfile",
            Title = "Import Nightly Settings",
            Description = "Imports settings from the nightly client",
            Section = SettingsSection.Other,
            Buttons =
            [
                new()
                {
                    Title = "Import",
                    Description = "Automatically import settings from nightly",
                    OnPressed = () =>
                    {
                        if (Directory.Exists(Constants.NIGHTLY_FOLDER))
                        {
                            ImportFromNightlySettings($"{Constants.NIGHTLY_FOLDER}/settings.json");
                        }
                    },
                },
            ],
            SaveToDisk = false,
        };

        ReplayStats = new(true)
        {
            Id = "ReplayStats",
            Title = "Replay Stats",
            Description = "The numbers at the side",
            Section = SettingsSection.Other,
            Visible = false,
        };

        ReplayTimingBar = new(true)
        {
            Id = "ReplayTimingBar",
            Title = "Replay Hit Timing Bar",
            Description = "How late the last hits were",
            Section = SettingsSection.Other,
            Visible = false,
        };

        ReplayMissMarks = new(true)
        {
            Id = "ReplayMissMarks",
            Title = "Replay Miss Marks",
            Description = "Where the misses are on the seek bar",
            Section = SettingsSection.Other,
            Visible = false,
        };

        ReplayDifficulty = new(true)
        {
            Id = "ReplayDifficulty",
            Title = "Replay Difficulty Graph",
            Description = "How hard each part of the map is, above the seek bar",
            Section = SettingsSection.Other,
            Visible = false,
        };

        ReplayHitboxes = new(false)
        {
            Id = "ReplayHitboxes",
            Title = "Replay Hitboxes",
            Description = "Where the middle of the cursor has to be to hit a note",
            Section = SettingsSection.Other,
            Visible = false,
        };

        ReplayCursorPath = new(false)
        {
            Id = "ReplayCursorPath",
            Title = "Replay Cursor Path",
            Description = "Where the cursor just was and goes next",
            Section = SettingsSection.Other,
            Visible = false,
        };

        ReplayFrameTimes = new(false)
        {
            Id = "ReplayFrameTimes",
            Title = "Replay Frame Times",
            Description = "How evenly the replay was recorded",
            Section = SettingsSection.Other,
            Visible = false,
        };

        MapSort = new(nameof(MapList.SortType.Alphabetical))
        {
            Id = "MapSort",
            Title = "Map Sort",
            Description = "Sort order of the Play menu map list",
            Section = SettingsSection.Other,
            Visible = false,
        };

        MapSortAscending = new(true)
        {
            Id = "MapSortAscending",
            Title = "Map Sort Ascending",
            Description = "Direction of the Play menu sort order",
            Section = SettingsSection.Other,
            Visible = false,
        };

        BrowseSource = new(nameof(MapSource.Rhythia))
        {
            Id = "BrowseSource",
            Title = "Browse Source",
            Description = "Where the Browse menu lists maps from",
            Section = SettingsSection.Other,
            Visible = false,
        };

        NightlyImportDialog = new(default)
        {
            Id = "NightlyImportDialog",
            Title = "", // this has no title because its supposed to be a button belonging to the field above
            Description = "",
            Section = SettingsSection.Other,
            Buttons =
            [
                new()
                {
                    Title = "Choose file",
                    Description = "Import manually from a nightly settings file",
                    OnPressed = () =>
                    {
                        SettingsMenu.Instance.ImportNightlyDialog.PopupCentered();
                    },
                },
            ],
            SaveToDisk = false,
        };

        ImportNightlyMeshes = new(default)
        {
            Id = "ImportNightlyMeshes",
            Title = "Import Nightly Meshes",
            Description = "Imports meshes from the nightly folder",
            Section = SettingsSection.Other,
            Buttons =
            [
                new()
                {
                    Title = "Import Nightly Meshes",
                    Description = "Imports meshes from the nightly folder",
                    OnPressed = () =>
                    {
                        importMeshesFromNightly();
                        SettingsManager.Instance.Settings.NoteMesh.List.Values = getAvailableMeshes();
                        SettingsMenu.Instance.RefreshList(SettingsManager.Instance.Settings.NoteMesh);
                    },
                },
            ],
            SaveToDisk = false,
        };

        ImportNightlyColorsets = new(default)
        {
            Id = "ImportNightlyColorsets",
            Title = "Import Nightly Colorsets",
            Description = "Imports colorsets from the nightly folder",
            Section = SettingsSection.Other,
            Buttons =
            [
                new()
                {
                    Title = "Import Nightly Colorsets",
                    Description = "Imports colorsets from the nightly folder",
                    OnPressed = () =>
                    {
                        importColorsetsFromNightly();
                        SettingsManager.Reload();
                        SettingsMenu.Instance.RefreshList(SettingsManager.Instance.Settings.NoteColors);
                    },
                },
            ],
            SaveToDisk = false,
        };

        SetUserFolderPath = new(Constants.USER_FOLDER)
        {
            Id = "SetUserFolderPath",
            Title = "Path To User Folder",
            Description = "Set the path where Rhythia stores it's files",
            Section = SettingsSection.Other,
            Placeholder = Constants.DEFAULT_USER_FOLDER,
            LineTranslation = false,
            UpdateAction = (value, _) =>
            {
                SettingsManager.SetUserFolder(value);
            },
            SaveToDisk = false,
        };

        SetUserFolderDialog = new(default)
        {
            Id = "SetUserFolderDialog",
            Title = "", // belongs to the field above
            Description = "",
            Section = SettingsSection.Other,
            Buttons =
            [
                new()
                {
                    Title = "Open Previous User Folder",
                    Description = "Open the path to the previously used User Folder",
                    OnPressed = () =>
                    {
                        if (Constants.PREVIOUS_USER_FOLDER == "")
                        {
                            var popup = new OptionPopup(
                                "No Previous User Folder Found",
                                "You have no previous user folder. Either you didn't change your User Folder (and that's fine) or the record of it got deleted."
                            );

                            popup.AddOption(
                                "Ok",
                                Callable.From(() =>
                                {
                                    SettingsMenu.Instance.Show();
                                })
                            );

                            SettingsMenu.Instance.Hide();
                            popup.Show();
                        }
                        else
                        {
                            OS.ShellShowInFileManager(Constants.PREVIOUS_USER_FOLDER);
                        }
                    },
                },
                new()
                {
                    Title = "Set User Folder Path",
                    Description = "Choose the path to the User Folder",
                    OnPressed = () =>
                    {
                        SettingsMenu.Instance.UserFolderDialog.PopupCentered();
                    },
                },
            ],
        };

        DisplayFPS = new(true)
        {
            Id = "DisplayFPS",
            Title = "Display FPS",
            Description = "Toggles the framerate counter in the corner",
            Section = SettingsSection.Other,
        };

        RecordReplays = new(true)
        {
            Id = "RecordReplays",
            Title = "Record Replays",
            Description = "Toggles recording for replays",
            Section = SettingsSection.Other,
        };

        KeepReplays = new(ReplayLibrary.KEEP_ALL)
        {
            Id = "KeepReplays",
            Title = "Keep Replays Of",
            Description = "Which replays are saved by themselves. Any other run can be saved on the results screen.",
            Section = SettingsSection.Other,
            List = new(ReplayLibrary.KEEP_ALL)
            {
                Values = [ReplayLibrary.KEEP_ALL, ReplayLibrary.KEEP_PASSES, ReplayLibrary.KEEP_BESTS, ReplayLibrary.KEEP_NONE],
            },
        };

        OptionalPlaytestParameters = new(true)
        {
            Id = "OptionalPlaytestParameters",
            Title = "Use Editor Playtest Settings",
            Description = "Takes \"Start From\" and \"Speed\" from external editors like the SSQE when using the \"Playtest\" button",
            Section = SettingsSection.Other,
        };

        HideNotifications = new(false)
        {
            Id = "HideNotifications",
            Title = "Hide Notifications",
            Description = "Hides notifications, important ones will still display",
            Section = SettingsSection.Other,
        };

        ResetToDefaults = new(default)
        {
            Id = "ResetToDefaults",
            Title = "Reset to Defaults",
            Description = "Resets all settings to default values",
            Section = SettingsSection.Other,
            Buttons =
            [
                new()
                {
                    Title = "Reset",
                    Description = "WARNING: THIS RESETS YOUR CURRENT PROFILE",
                    OnPressed = () =>
                    {
                        SettingsManager.ResetToDefaults();
                    },
                },
            ],
        };

        #endregion

        updateApproachTime();
    }

    #endregion

    /// <summary>
    /// Orders all the <see cref="SettingsItem{T}"/> that is present in the <see cref="SettingsProfile"/>
    /// into a dictionary dependent of their <see cref="SettingsSection"/>
    /// </summary>
    /// <returns>Dictionary of Lists that has ordered <see cref="SettingsItem{T}"/></returns>
    public Dictionary<SettingsSection, List<ISettingsItem>> ToOrderedSectionList()
    {
        var dictionary = new Dictionary<SettingsSection, List<ISettingsItem>>();

        foreach (SettingsSection section in Enum.GetValues<SettingsSection>())
        {
            dictionary.Add(section, []);
        }

        var items = typeof(SettingsProfile)
            .GetProperties()
            .Where(p => typeof(ISettingsItem).IsAssignableFrom(p.PropertyType))
            .Where(p => Attribute.IsDefined(p, typeof(OrderAttribute)))
            .OrderBy(p => ((OrderAttribute)p.GetCustomAttributes(typeof(OrderAttribute), false).Single()).Order)
            .Select(p => (ISettingsItem)p.GetValue(this))
            .ToList();

        foreach (var item in items)
        {
            dictionary[item.Section].Add(item);
        }

        return dictionary;
    }

    private static SettingsItem<Variant> soundFileSetting(string name) =>
        new(default)
        {
            Id = name == CustomSounds.HIT ? "HitSoundFile" : "MissSoundFile",
            Title = $"{CustomSounds.Label(name)} File",
            Description =
                $"Pick your own {CustomSounds.Label(name).ToLowerInvariant()} (mp3, ogg or wav). You can also drop a sound file onto this setting.",
            Section = SettingsSection.Audio,
            Buttons =
            [
                new()
                {
                    Title = "Choose File",
                    Description = "Pick a sound file",
                    OnPressed = () => CustomSounds.Choose(name),
                },
                new()
                {
                    Title = "Preview",
                    Description = "Play the current sound",
                    OnPressed = () => CustomSounds.Preview(name),
                },
                new()
                {
                    Title = "Default",
                    Description = "Use the skin's sound again",
                    OnPressed = () => CustomSounds.Reset(name),
                },
            ],
            SaveToDisk = false,
        };

    private void updateApproachTime()
    {
        ApproachTime.Value = ApproachDistance / ApproachRate;
    }

    private void updateWindowMode()
    {
        DisplayServer.WindowSetMode(
            Enum.Parse<WindowDisplayMode>(WindowMode.Value) switch
            {
                WindowDisplayMode.Fullscreen => DisplayServer.WindowMode.ExclusiveFullscreen,
                WindowDisplayMode.Borderless => DisplayServer.WindowMode.Fullscreen,
                _ => DisplayServer.WindowMode.Windowed,
            }
        );
    }

    private static List<string> getAvailableMeshes()
    {
        List<string> meshes = ["skin"];
        string meshDir = $"{Constants.USER_FOLDER}/meshes";

        if (Directory.Exists(meshDir))
        {
            string[] objFiles = Directory.GetFiles(meshDir, "*.obj");
            foreach (string file in objFiles)
            {
                meshes.Add(Path.GetFileNameWithoutExtension(file));
            }
        }

        return meshes;
    }

    private static List<string> getAvailableSpaces()
    {
        List<string> spaces =
        [
            "skin",
            "circulartunnel",
            "conspiracy",
            "galaxy",
            "grid",
            "relic",
            "solid",
            "squircles",
            "tritunnel",
            "tunnel",
            "void",
            "vortex",
            "waves",
        ];
        string spaceDir = $"{Constants.USER_FOLDER}/spaces";

        if (Directory.Exists(spaceDir))
        {
            string[] objFiles = Directory.GetFiles(spaceDir, "*.tscn");
            foreach (string file in objFiles)
            {
                spaces.Add(Path.GetFileNameWithoutExtension(file));
            }
        }

        return spaces;
    }

    public static void ImportFromNightlySettings(string settingsPath)
    {
        string nightlySettings = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;

        if (nightlySettings == null)
        {
            ToastNotification.Notify("Nightly settings not found, choose the settings file manually.");
            return;
        }

        JsonDocument parsed;

        try
        {
            parsed = JsonDocument.Parse(nightlySettings);
        }
        catch (JsonException exception)
        {
            Logger.Error(exception);
            ToastNotification.Notify("Could not read the Nightly settings file", 2);
            return;
        }

        using JsonDocument json = parsed;
        JsonElement root = json.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            ToastNotification.Notify("Could not read the Nightly settings file", 2);
            return;
        }

        // A value of the wrong type (or null) counts as missing, so the setting keeps its default
        T? getSetting<T>(string key)
            where T : struct
        {
            if (root.TryGetProperty(key, out JsonElement element))
            {
                try
                {
                    return element.Deserialize<T>();
                }
                catch (Exception exception) when (exception is JsonException or InvalidOperationException or NotSupportedException)
                {
                    return null;
                }
            }

            return null;
        }

        // needs a separate helper for strings due to the struct constraint in getSetting()
        string? getStringSetting(string key)
        {
            if (root.TryGetProperty(key, out JsonElement element) && element.ValueKind == JsonValueKind.String)
            {
                return element.GetString();
            }

            return null;
        }

        double importVolume(string nightlyKey, double range)
        {
            double? channelDb = getSetting<double>(nightlyKey);

            if (channelDb == null)
            {
                return 50;
            }

            double masterDb = getSetting<double>("master_volume") ?? 20 * Math.Log10(0.5);
            double totalDb = Math.Clamp(masterDb + channelDb.Value, -80, 0);

            return SoundManager.ComputeVolumeFromDb((float)totalDb, 100, (float)range);
        }

        SettingsProfile nightlyProfile = new SettingsProfile();

        Dictionary<string, Func<Variant>> conversions = new()
        {
            // sensitivity scales with fov but in nightly it doesnt
            ["Sensitivity"] = () => getSetting<double>("sensitivity") * 2.16 * (70 / (getSetting<double>("fov") ?? 70)) ?? nightlyProfile.Sensitivity,
            ["AbsoluteSensitivity"] = () => getSetting<double>("absolute_scale") ?? nightlyProfile.AbsoluteSensitivity,
            ["AbsoluteInput"] = () => getSetting<bool>("absolute_mode") ?? nightlyProfile.AbsoluteInput,
            ["CursorDrift"] = () => getSetting<bool>("enable_drift_cursor") ?? nightlyProfile.CursorDrift,
            ["ApproachRate"] = () => getSetting<double>("approach_rate") ?? nightlyProfile.ApproachRate,
            ["ApproachDistance"] = () => getSetting<double>("spawn_distance") ?? nightlyProfile.ApproachDistance,
            ["Pushback"] = () => getSetting<bool>("do_note_pushback") ?? nightlyProfile.Pushback,
            ["CameraParallax"] = () => getSetting<double>("parallax") * 0.025 ?? nightlyProfile.CameraParallax,
            ["HUDParallax"] = () => getSetting<double>("ui_parallax") * 0.025 ?? nightlyProfile.HUDParallax,
            ["FoV"] = () => getSetting<double>("fov") ?? nightlyProfile.FoV,
            ["Colors"] = () => getStringSetting("selected_colorset") ?? nightlyProfile.NoteColors,
            ["NoteMesh"] = () => getStringSetting("selected_mesh") ?? nightlyProfile.NoteMesh,
            ["NoteSize"] = () => getSetting<double>("note_size") * 0.875 ?? nightlyProfile.NoteSize,
            ["NoteOpacity"] = () => getSetting<double>("note_opacity") ?? nightlyProfile.NoteOpacity,
            ["CursorScale"] = () => getSetting<double>("cursor_scale") ?? nightlyProfile.CursorScale,
            ["CursorRotation"] = () => getSetting<double>("cursor_spin") ?? nightlyProfile.CursorRotation,
            ["CursorTrail"] = () => getSetting<bool>("cursor_trail") ?? nightlyProfile.CursorTrail,
            ["TrailTime"] = () => getSetting<double>("trail_time") ?? nightlyProfile.TrailTime,
            ["TrailDetail"] = () => getSetting<double>("trail_detail") ?? nightlyProfile.TrailDetail,
            ["SimpleHUD"] = () => getSetting<bool>("simple_hud") ?? nightlyProfile.SimpleHUD,
            ["HitPopups"] = () => getSetting<bool>("score_popup") ?? nightlyProfile.HitPopups,
            ["MissPopups"] = () => getSetting<bool>("show_miss_effect") ?? nightlyProfile.MissPopups,
            ["WindowMode"] = () =>
                getSetting<bool>("window_fullscreen") is bool fullscreen
                    ? (fullscreen ? nameof(WindowDisplayMode.Fullscreen) : nameof(WindowDisplayMode.Windowed))
                    : nightlyProfile.WindowMode,
            ["FPS"] = () => getSetting<int>("target_fps") ?? nightlyProfile.FPS,
            ["VolumeMaster"] = () => 100,
            ["VolumeMusic"] = () => importVolume("music_volume", 70),
            ["VolumeHitSound"] = () => importVolume("hit_volume", 80),
            ["VolumeMissSound"] = () => importVolume("miss_volume", 80),
            ["VolumeSFX"] = () => importVolume("fail_volume", 80),
            ["EnableHitSound"] = () => getSetting<bool>("play_hit_snd") ?? nightlyProfile.EnableHitSound,
            ["EnableMissSound"] = () => getSetting<bool>("play_miss_snd") ?? nightlyProfile.EnableMissSound,
            ["EnableMenuMusic"] = () => getSetting<bool>("play_menu_music") ?? nightlyProfile.EnableMenuMusic,
            ["AutoplayJukebox"] = () => getSetting<bool>("auto_preview_song") ?? nightlyProfile.AutoplayJukebox,
            ["LocalOffset"] = () => getSetting<double>("music_offset") ?? nightlyProfile.LocalOffset,
            ["RecordReplays"] = () => getSetting<bool>("record_replays") ?? nightlyProfile.RecordReplays,
        };

        var settingsById = typeof(SettingsProfile)
            .GetProperties()
            .Where(p => typeof(ISettingsItem).IsAssignableFrom(p.PropertyType))
            .Select(p => (ISettingsItem)p.GetValue(nightlyProfile))
            .ToDictionary(item => item.Id);

        // One bad value skips only its setting; numbers are kept in the range of the setting's slider
        foreach (var (id, convert) in conversions)
        {
            if (!settingsById.TryGetValue(id, out ISettingsItem setting))
            {
                continue;
            }

            try
            {
                Variant value = convert();

                if (setting.Slider != null && value.VariantType is Variant.Type.Float or Variant.Type.Int)
                {
                    double number = value.AsDouble();

                    if (!double.IsFinite(number))
                    {
                        continue;
                    }

                    value = Math.Clamp(number, setting.Slider.MinValue, setting.Slider.MaxValue);
                }

                setting.SetVariant(value);
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
            }
        }

        // prevents overriding existing 'nightly' profile
        string getProfileName(string baseName)
        {
            string profilesDir = $"{Constants.USER_FOLDER}/profiles";
            Directory.CreateDirectory(profilesDir);

            string name = baseName;
            int suffix = 0;

            while (File.Exists($"{profilesDir}/{name}.json"))
            {
                suffix++;
                name = $"{baseName}-{suffix}";
            }

            return name;
        }

        string profileName = getProfileName("nightly");
        string profileJson = SettingsProfileConverter.Serialize(nightlyProfile);
        FileOperations.WriteSafely($"{Constants.USER_FOLDER}/profiles/{profileName}.json", profileJson);

        SettingsManager.Save();
        SettingsManager.SetCurrentProfile(profileName);
        SettingsManager.Load();
        SettingsMenu.Instance.UpdateProfileSelection();

        ToastNotification.Notify(I18n.Tr("Created profile '{0}'", profileName), autoTraslate: false);
    }

    public static void ConfigureSetUserFolderPath(string userFolderPath)
    {
        SettingsManager.Instance.Settings.SetUserFolderPath.Value = userFolderPath;
    }

    private static void importColorsetsFromNightly()
    {
        string nightlyColorsetsDir = $"{Constants.NIGHTLY_FOLDER}/colorsets";
        string colorsetsDir = $"{Constants.USER_FOLDER}/colorsets";
        int importedCount = 0;

        if (!Directory.Exists(nightlyColorsetsDir))
        {
            ToastNotification.Notify("The nightly colorsets folder doesn't exist");
            return;
        }

        Directory.CreateDirectory(colorsetsDir);

        foreach (string file in Directory.GetFiles(nightlyColorsetsDir))
        {
            string fileName = Path.GetFileName(file);
            string destinationPath = $"{colorsetsDir}/{fileName}";

            if (!File.Exists(destinationPath))
            {
                File.Copy(file, destinationPath);
                importedCount++;
            }
        }

        ToastNotification.Notify(I18n.Tr("Imported {0} colorsets from nightly", importedCount), autoTraslate: false);
    }

    private static void importMeshesFromNightly()
    {
        string nightlyMeshesDir = $"{Constants.NIGHTLY_FOLDER}/meshes";
        string meshesDir = $"{Constants.USER_FOLDER}/meshes";
        int importedCount = 0;

        if (!Directory.Exists(nightlyMeshesDir))
        {
            ToastNotification.Notify("The nightly meshes folder doesn't exist");
            return;
        }

        Directory.CreateDirectory(meshesDir);

        foreach (string file in Directory.GetFiles(nightlyMeshesDir, "*.obj"))
        {
            string fileName = Path.GetFileName(file);
            string destinationPath = $"{meshesDir}/{fileName}";

            if (!File.Exists(destinationPath))
            {
                string mtlFile = Path.ChangeExtension(file, ".mtl");
                string mtlDestinationPath = $"{meshesDir}/{Path.GetFileName(mtlFile)}";

                File.Copy(file, destinationPath);
                if (File.Exists(mtlFile))
                {
                    File.Copy(mtlFile, mtlDestinationPath);
                }
                importedCount++;
            }
        }

        ToastNotification.Notify(I18n.Tr("Imported {0} meshes from nightly", importedCount), autoTraslate: false);
    }
}
