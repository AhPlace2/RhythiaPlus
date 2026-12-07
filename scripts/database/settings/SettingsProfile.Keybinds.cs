using Godot;

/// <summary>
/// Rebindable in-game keys, stored as Godot key names (see <see cref="OS.GetKeycodeString"/>)
/// </summary>
public partial class SettingsProfile
{
    [Order]
    public SettingsItem<string> KeyPause { get; private set; }

    [Order]
    public SettingsItem<string> KeySkip { get; private set; }

    [Order]
    public SettingsItem<string> KeyRestart { get; private set; }

    [Order]
    public SettingsItem<string> KeyQuit { get; private set; }

    [Order]
    public SettingsItem<string> KeyReplayViewer { get; private set; }

    [Order]
    public SettingsItem<string> KeyOrthogonalCamera { get; private set; }

    [Order]
    public SettingsItem<string> KeyToggleFade { get; private set; }

    [Order]
    public SettingsItem<string> KeyTogglePushback { get; private set; }

    /// <summary>
    /// Held while scrolling
    /// </summary>
    [Order]
    public SettingsItem<string> KeyScrollSensitivity { get; private set; }

    /// <summary>
    /// Held while scrolling
    /// </summary>
    [Order]
    public SettingsItem<string> KeyScrollApproach { get; private set; }

    /// <summary>
    /// Held while scrolling
    /// </summary>
    [Order]
    public SettingsItem<string> KeyScrollDistance { get; private set; }

    [Order]
    public SettingsItem<string> KeyBookmark { get; private set; }

    [Order]
    public SettingsItem<string> KeyClick1 { get; private set; }

    [Order]
    public SettingsItem<string> KeyClick2 { get; private set; }

    [Order]
    public SettingsItem<string> KeyReplaySlower { get; private set; }

    [Order]
    public SettingsItem<string> KeyReplayFaster { get; private set; }

    [Order]
    public SettingsItem<string> KeyReplayPreviousMiss { get; private set; }

    [Order]
    public SettingsItem<string> KeyReplayNextMiss { get; private set; }

    [Order]
    public SettingsItem<Variant> ResetKeybinds { get; private set; }

    private void initKeybinds()
    {
        KeyPause = keybind("KeyPause", "Pause", "Pauses or resumes the game", Key.Escape);
        KeySkip = keybind("KeySkip", "Skip / Pause", "Skips intros and breaks, hold to pause", Key.Space);
        KeyRestart = keybind("KeyRestart", "Restart", "Restarts the current map", Key.Quoteleft);
        KeyQuit = keybind("KeyQuit", "Quit", "Hold to quit the current map", Key.R);
        KeyReplayViewer = keybind("KeyReplayViewer", "Replay Viewer", "Toggles the replay viewer controls", Key.F2);
        KeyOrthogonalCamera = keybind("KeyOrthogonalCamera", "Replay Top View", "Toggles the top-down camera in replays", Key.F3);
        KeyToggleFade = keybind("KeyToggleFade", "Toggle Fade", "Toggles note fade-in while playing", Key.F);
        KeyTogglePushback = keybind("KeyTogglePushback", "Toggle Pushback", "Toggles note pushback while playing", Key.P);
        KeyScrollSensitivity = keybind("KeyScrollSensitivity", "Sensitivity + Scroll", "Hold and scroll in a game to change the sensitivity", Key.S);
        KeyScrollApproach = keybind(
            "KeyScrollApproach",
            "Approach + Scroll",
            "Hold and scroll in a game to change approach rate and distance together, so notes show for the same time",
            Key.A
        );
        KeyScrollDistance = keybind(
            "KeyScrollDistance",
            "Approach Distance + Scroll",
            "Hold and scroll in a game to change only the approach distance",
            Key.D
        );
        KeyBookmark = keybind("KeyBookmark", "Add Bookmark", "Marks this time of the map, to start from it later", Key.B);
        KeyClick1 = keybind("KeyClick1", "Click 1", "Hits notes with the Click modifier, like the left mouse button", Key.Z);
        KeyClick2 = keybind("KeyClick2", "Click 2", "Hits notes with the Click modifier, like the left mouse button", Key.X);

        KeyReplaySlower = keybind("KeyReplaySlower", "Replay Slower", "Plays a replay slower", Key.Down);
        KeyReplayFaster = keybind("KeyReplayFaster", "Replay Faster", "Plays a replay faster", Key.Up);
        KeyReplayPreviousMiss = keybind("KeyReplayPreviousMiss", "Replay Previous Miss", "Jumps to the miss before in a replay", Key.Left);
        KeyReplayNextMiss = keybind("KeyReplayNextMiss", "Replay Next Miss", "Jumps to the next miss in a replay", Key.Right);

        ResetKeybinds = new(default)
        {
            Id = "ResetKeybinds",
            Title = "Reset Keybinds",
            Description = "Restores the default in-game keys",
            Section = SettingsSection.Keybinds,
            Buttons =
            [
                new()
                {
                    Title = "Reset",
                    Description = "Restores the default in-game keys",
                    OnPressed = () =>
                    {
                        var settings = SettingsManager.Instance.Settings;

                        foreach (
                            SettingsItem<string> item in new[]
                            {
                                settings.KeyPause,
                                settings.KeySkip,
                                settings.KeyRestart,
                                settings.KeyQuit,
                                settings.KeyReplayViewer,
                                settings.KeyOrthogonalCamera,
                                settings.KeyToggleFade,
                                settings.KeyTogglePushback,
                                settings.KeyScrollSensitivity,
                                settings.KeyScrollApproach,
                                settings.KeyScrollDistance,
                                settings.KeyBookmark,
                                settings.KeyClick1,
                                settings.KeyClick2,
                                settings.KeyReplaySlower,
                                settings.KeyReplayFaster,
                                settings.KeyReplayPreviousMiss,
                                settings.KeyReplayNextMiss,
                            }
                        )
                        {
                            item.Reset();
                        }
                    },
                },
            ],
            SaveToDisk = false,
        };
    }

    private static SettingsItem<string> keybind(string id, string title, string description, Key key) =>
        new(OS.GetKeycodeString(key))
        {
            Id = id,
            Title = title,
            Description = description + " (click the box, then press a key)",
            Section = SettingsSection.Keybinds,
            Placeholder = OS.GetKeycodeString(key),
            LineTranslation = false,
            KeyCapture = true,
        };

    /// <summary>
    /// Parses a stored key name, falling back to <paramref name="fallback"/> when empty or unknown
    /// </summary>
    public static Key ParseKey(string name, Key fallback)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return fallback;
        }

        Key key = OS.FindKeycodeFromString(name.Trim());

        return key == Key.None ? fallback : key;
    }
}
