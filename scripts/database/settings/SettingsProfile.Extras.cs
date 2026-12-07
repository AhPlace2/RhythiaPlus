using Godot;

/// <summary>
/// Player options suggested by the community. The properties are with the others, which sets their order in the menu.
/// </summary>
public partial class SettingsProfile
{
    private void initExtras()
    {
        MapApproachSpeeds = new(true)
        {
            Id = "MapApproachSpeeds",
            Title = "Map Approach Speeds",
            Description = "Lets mappers make parts of a map approach faster or slower. Off keeps your approach rate everywhere",
            Section = SettingsSection.Gameplay,
        };

        FovKick = new(0)
        {
            Id = "FovKick",
            Title = "Hit Zoom",
            Description = "Zooms the view in for a moment with every hit, in degrees of the field of view (0 = off)",
            Section = SettingsSection.Gameplay,
            Slider = slider(0, 10, 0.5f),
        };

        UnpauseCountdown = new(0)
        {
            Id = "UnpauseCountdown",
            Title = "Unpause Countdown",
            Description = "Seconds to get ready after resuming a paused game (0 = off)",
            Section = SettingsSection.Gameplay,
            Slider = slider(0, 5, 1),
        };

        PerfectionAccuracy = new(95)
        {
            Id = "PerfectionAccuracy",
            Title = "Perfection Accuracy",
            Description = "The Perfection modifier fails a run as soon as it can no longer end with this accuracy",
            Section = SettingsSection.Gameplay,
            Slider = slider(50, 100, 0.5f),
        };

        SaveFailedScores = new(true)
        {
            Id = "SaveFailedScores",
            Title = "Save Failed Scores",
            Description = "Keeps failed and quit runs on a map's leaderboard too",
            Section = SettingsSection.Gameplay,
        };

        SpaceSpeed = new(1)
        {
            Id = "SpaceSpeed",
            Title = "Space Speed",
            Description = "How fast the spaces move in the menu and in games (0 = still)",
            Section = SettingsSection.Spaces,
            Slider = slider(0, 3, 0.05f),
        };

        HighlightNextNote = new(false)
        {
            Id = "HighlightNextNote",
            Title = "Highlight Next Note",
            Description = "Shows the next note to hit in its own color",
            Section = SettingsSection.Notes,
        };

        NextNoteColor = new(Colors.White)
        {
            Id = "NextNoteColor",
            Title = "Next Note Color",
            Description = "The color of the next note (only with Highlight Next Note)",
            Section = SettingsSection.Notes,
        };

        ApproachColorFade = new(false)
        {
            Id = "ApproachColorFade",
            Title = "Approach Color Fade",
            Description = "Notes start in another color and fade to their own while they approach",
            Section = SettingsSection.Notes,
        };

        ApproachColor = new(Color.Color8(90, 110, 255))
        {
            Id = "ApproachColor",
            Title = "Approach Color",
            Description = "The color of far notes (only with Approach Color Fade)",
            Section = SettingsSection.Notes,
        };

        SnapColors = new(false)
        {
            Id = "SnapColors",
            Title = "Color Notes by Snap",
            Description =
                "Red on the beat, blue 1/2, purple 1/3, yellow 1/4, pink 1/6, orange 1/8, gray anything else. Uses the map's BPM, or one worked out from its notes",
            Section = SettingsSection.Notes,
        };

        NoteNumbers = new(false)
        {
            Id = "NoteNumbers",
            Title = "Combo Numbers",
            Description = "Shows on each of the next notes the combo you get with it",
            Section = SettingsSection.Notes,
        };

        FirstNoteMarker = new(false)
        {
            Id = "FirstNoteMarker",
            Title = "First Note Marker",
            Description = "A square closes in on the first note, and on the first one after a break",
            Section = SettingsSection.Notes,
        };

        HitAnimation = new("skin")
        {
            Id = "HitAnimation",
            Title = "Hit Animation",
            Description = "What a note does when you hit it",
            Section = SettingsSection.Notes,
            List = new("skin") { Values = ["skin", .. HitEffects.KINDS, "none"] },
        };

        MissAnimation = new("none")
        {
            Id = "MissAnimation",
            Title = "Miss Animation",
            Description = "What a note does when you miss it",
            Section = SettingsSection.Notes,
            List = new("none") { Values = ["none", .. HitEffects.KINDS] },
        };

        SmartTrail = new(false)
        {
            Id = "SmartTrail",
            Title = "Smart Trail",
            Description = "Shows the cursor trail only while the cursor moves fast, so it doesn't cover notes",
            Section = SettingsSection.Cursor,
        };

        RenderScale = new(100)
        {
            Id = "RenderScale",
            Title = "Render Resolution",
            Description = "Resolution of notes and spaces in percent of the window. Lower is faster; text stays sharp",
            Section = SettingsSection.Video,
            Slider = slider(25, 100, 5),
            UpdateAction = (value, _) => SceneManager.UpdateRenderScale((float)value / 100),
        };

        SongPitch = new(0)
        {
            Id = "SongPitch",
            Title = "Song Pitch",
            Description = "Raises or lowers the pitch of songs in semitones, without changing their speed",
            Section = SettingsSection.Audio,
            Slider = slider(-12, 12, 1),
        };

        StartupSong = new("")
        {
            Id = "StartupSong",
            Title = "Startup Song",
            Description = "The map whose song plays when the game starts (needs Autoplay Jukebox)",
            Section = SettingsSection.Audio,
            Placeholder = "Random",
            LineTranslation = false,
            Buttons =
            [
                new()
                {
                    Title = "Selected Map",
                    Description = "Use the map that is selected in the map list",
                    OnPressed = () =>
                    {
                        if (Lobby.Map != null)
                        {
                            SettingsManager.Instance.Settings.StartupSong.Value = Lobby.Map.Name;
                        }
                    },
                },
                new()
                {
                    Title = "Random",
                    Description = "Start with a random song",
                    OnPressed = () => SettingsManager.Instance.Settings.StartupSong.Value = "",
                },
            ],
        };

        MuteUnfocused = new(false)
        {
            Id = "MuteUnfocused",
            Title = "Mute When Tabbed Out",
            Description = "No sound while another window is used",
            Section = SettingsSection.Audio,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    SoundManager.UpdateFocus();
                }
            },
        };

        StopMusicOnDeath = new(false)
        {
            Id = "StopMusicOnDeath",
            Title = "Stop Music On Death",
            Description = "The song stays off on the results screen after a failed run",
            Section = SettingsSection.Audio,
        };

        MenuFont = new(CustomFonts.SKIN)
        {
            Id = "MenuFont",
            Title = "Menu Font",
            Description = "The font of the menus: the skin's, or a .ttf or .otf file from the fonts folder",
            Section = SettingsSection.Other,
            ListTranslation = false,
            UpdateAction = (_, init) =>
            {
                if (!init)
                {
                    CustomFonts.Apply();
                }
            },
            Buttons =
            [
                new()
                {
                    Title = "Fonts Folder",
                    Description = "Put .ttf or .otf files here, then restart the game",
                    OnPressed = () => OS.ShellOpen(CustomFonts.Folder),
                },
            ],
            List = new(CustomFonts.SKIN) { Values = CustomFonts.Names() },
        };
    }

    private static SettingsSlider slider(float min, float max, float step) =>
        new()
        {
            Step = step,
            MinValue = min,
            MaxValue = max,
        };
}
