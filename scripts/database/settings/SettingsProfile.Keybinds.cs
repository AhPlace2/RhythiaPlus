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
