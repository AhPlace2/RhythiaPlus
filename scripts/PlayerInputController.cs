using System;
using Godot;

public partial class PlayerInputController : Node
{
    // Keys are read from the Keybinds settings section

    /// <summary>
    /// Fired when the mouse moves.
    /// <para>
    /// First parameter is relative movement (delta),
    /// second parameter is absolute screen position.
    /// </para>
    /// </summary>
    public event Action<Vector2, Vector2> OnMouseMove;

    public event Action OnTogglePaused;
    public event Action OnRestartPressed;
    public event Action OnQuitPressed;
    public event Action OnQuitReleased;
    public event Action OnToggleReplayViewerVisibility;
    public event Action OnToggleShowOrthonogalCamera;
    public event Action OnPauseOrSkipPressed;
    public event Action OnPauseOrSkipReleased;
    public event Action OnToggleFade;
    public event Action OnTogglePushback;
    public event Action OnBookmark;

    /// <summary>
    /// -1 for slower, 1 for faster
    /// </summary>
    public event Action<int> OnReplaySpeed;

    /// <summary>
    /// True for the next miss, false for the previous one
    /// </summary>
    public event Action<bool> OnReplayMiss;

    /// <summary>
    /// One of the keys that work like the left mouse button
    /// </summary>
    public event Action OnClickKey;
    public event Action<bool> OnLeftMouseButton;
    public bool IsEnabled { get; private set; } = true;

    public override void _Input(InputEvent @event)
    {
        if (!IsEnabled)
            return;

        handleInput(@event);
    }

    private void handleInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseMotion:
            case InputEventMouseButton { ButtonIndex: MouseButton.Left }:
                handleMouseInput(@event);
                break;
            case InputEventKey key when isBound(key):
                handleKeyboardInput(@event);
                break;
        }
    }

    private void handleMouseInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            // In real pixels, so the UI scale does not change the sensitivity
            OnMouseMove?.Invoke(motion.ScreenRelative, motion.Position * UiScale.Factor);
        }

        if (@event is InputEventMouseButton mouseButton)
        {
            // Fast clicks on a stream count as double clicks
            if (!mouseButton.Pressed)
                return;

            OnLeftMouseButton?.Invoke(mouseButton.Pressed);
        }
    }

    private void handleKeyboardInput(InputEvent @event)
    {
        var key = (InputEventKey)@event;

        // Functionality with pressing and releasing

        if (key.Echo)
            return;

        Key physical = KeyOf(key);
        var settings = SettingsManager.Instance.Settings;

        // Releasing a key always counts, so nothing stays held
        if (key.Pressed && isMeantForMenu(physical, settings))
            return;

        if (physical == SettingsProfile.ParseKey(settings.KeyQuit, Key.R))
        {
            if (key.Pressed)
            {
                OnQuitPressed?.Invoke();
            }
            else
            {
                OnQuitReleased?.Invoke();
            }
        }

        if (physical == SettingsProfile.ParseKey(settings.KeySkip, Key.Space))
        {
            if (key.Pressed)
            {
                OnPauseOrSkipPressed?.Invoke();
            }
            else
            {
                OnPauseOrSkipReleased?.Invoke();
            }
        }

        // Functionality with only pressing

        if (!key.Pressed || key.Echo)
            return;

        if (physical == SettingsProfile.ParseKey(settings.KeyPause, Key.Escape))
        {
            OnTogglePaused?.Invoke();
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyRestart, Key.Quoteleft))
        {
            OnRestartPressed?.Invoke();
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyReplayViewer, Key.F2))
        {
            OnToggleReplayViewerVisibility?.Invoke();
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyOrthogonalCamera, Key.F3))
        {
            OnToggleShowOrthonogalCamera?.Invoke();
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyToggleFade, Key.F))
        {
            OnToggleFade?.Invoke();
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyTogglePushback, Key.P))
        {
            OnTogglePushback?.Invoke();
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyBookmark, Key.B))
        {
            OnBookmark?.Invoke();
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyReplaySlower, Key.Down))
        {
            OnReplaySpeed?.Invoke(-1);
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyReplayFaster, Key.Up))
        {
            OnReplaySpeed?.Invoke(1);
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyReplayPreviousMiss, Key.Left))
        {
            OnReplayMiss?.Invoke(false);
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyReplayNextMiss, Key.Right))
        {
            OnReplayMiss?.Invoke(true);
        }
        if (physical == SettingsProfile.ParseKey(settings.KeyClick1, Key.Z) || physical == SettingsProfile.ParseKey(settings.KeyClick2, Key.X))
        {
            OnClickKey?.Invoke();
        }
    }

    /// <summary>
    /// Whether a key is typed into a text field or pressed while the settings are open, where only the pause key still
    /// does something
    /// </summary>
    private bool isMeantForMenu(Key physical, SettingsProfile settings)
    {
        bool typing = GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;

        if (physical == SettingsProfile.ParseKey(settings.KeyPause, Key.Escape))
        {
            return typing && physical != Key.Escape;
        }

        return typing || SettingsManager.Shown;
    }

    /// <summary>
    /// The key as the keybinds are stored, wherever the keyboard layout puts its letter
    /// </summary>
    public static Key KeyOf(InputEventKey key) => key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;

    private static bool isBound(InputEventKey key)
    {
        var settings = SettingsManager.Instance.Settings;
        Key physical = KeyOf(key);

        return physical == SettingsProfile.ParseKey(settings.KeyPause, Key.Escape)
            || physical == SettingsProfile.ParseKey(settings.KeySkip, Key.Space)
            || physical == SettingsProfile.ParseKey(settings.KeyRestart, Key.Quoteleft)
            || physical == SettingsProfile.ParseKey(settings.KeyQuit, Key.R)
            || physical == SettingsProfile.ParseKey(settings.KeyReplayViewer, Key.F2)
            || physical == SettingsProfile.ParseKey(settings.KeyOrthogonalCamera, Key.F3)
            || physical == SettingsProfile.ParseKey(settings.KeyToggleFade, Key.F)
            || physical == SettingsProfile.ParseKey(settings.KeyTogglePushback, Key.P)
            || physical == SettingsProfile.ParseKey(settings.KeyBookmark, Key.B)
            || physical == SettingsProfile.ParseKey(settings.KeyReplaySlower, Key.Down)
            || physical == SettingsProfile.ParseKey(settings.KeyReplayFaster, Key.Up)
            || physical == SettingsProfile.ParseKey(settings.KeyReplayPreviousMiss, Key.Left)
            || physical == SettingsProfile.ParseKey(settings.KeyReplayNextMiss, Key.Right)
            || physical == SettingsProfile.ParseKey(settings.KeyClick1, Key.Z)
            || physical == SettingsProfile.ParseKey(settings.KeyClick2, Key.X);
    }

    public void ToggleState() => IsEnabled = !IsEnabled;
}
