using System;
using System.Globalization;
using Godot;

public partial class PauseMenu : Panel
{
    public bool Shown = false;

    [Export]
    private Game game;

    [Export]
    private Runner runner;

    [Export]
    private Button hide;

    [Export]
    private Button resume;

    [Export]
    private Button restart;

    [Export]
    private Button settings;

    [Export]
    private Button quit;

    private Label countdown;
    private double countdownLeft;

    public override void _Ready()
    {
        hide.Pressed += () => HideMenu();
        resume.Pressed += () => HideMenu();
        restart.Pressed += game.Restart;
        settings.Pressed += () =>
        {
            SettingsMenu.Instance.ShowMenu();
        };
        quit.Pressed += runner.GiveUp;

        countdown = new()
        {
            Name = "UnpauseCountdown",
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Theme = Theme,
        };
        countdown.AddThemeFontSizeOverride("font_size", 128);
        countdown.AddThemeConstantOverride("outline_size", 24);
        countdown.AddThemeColorOverride("font_outline_color", new(0, 0, 0, 0.6f));
        countdown.SetAnchorsPreset(LayoutPreset.FullRect);
        game.CallDeferred(Node.MethodName.AddChild, countdown);
    }

    public override void _Process(double delta)
    {
        if (countdownLeft <= 0)
        {
            return;
        }

        countdownLeft -= delta;

        if (countdownLeft <= 0)
        {
            stopCountdown();
            play(true);
        }
        else
        {
            countdown.Text = Math.Ceiling(countdownLeft).ToString(CultureInfo.InvariantCulture);
        }
    }

    private void stopCountdown()
    {
        countdownLeft = 0;
        countdown.Visible = false;
    }

    private void play(bool playing)
    {
        // Ended in the meantime, e.g. by a restart
        if (playing && runner.Attempt.Stopped)
        {
            return;
        }

        runner.Playing = playing;
        SoundManager.Song.PitchScale = (float)(runner.Attempt.Speed * runner.PlaybackSpeed);
        SoundManager.Song.StreamPaused = !playing;
    }

    public void ShowMenu(bool show = true, bool instant = false)
    {
        var attempt = runner.Attempt;

        // counted like Runner.Pause() does; not routed through it because that also re-syncs the song,
        // which must not happen on the HideMenu call in Game.Load before the map's audio is loaded
        if (show && runner.Playing && attempt != null && !attempt.Stopped)
        {
            attempt.Pauses++;
        }

        bool countsDown = Shown && !show && !instant && !attempt.IsReplay && attempt.Settings.UnpauseCountdown > 0;

        Shown = show;
        stopCountdown();

        if (countsDown)
        {
            countdownLeft = attempt.Settings.UnpauseCountdown;
            countdown.Text = countdownLeft.ToString(CultureInfo.InvariantCulture);
            countdown.Visible = true;
        }
        else
        {
            play(!Shown);
        }

        MenuCursor.Instance.UpdateVisible(Shown && SettingsManager.Instance.Settings.UseCursorInMenus.Value);

        if (Shown)
        {
            Visible = true;
            Input.WarpMouse(GetViewport().GetWindow().Size / 2);
        }
        else
        {
            // Re-sync the audio just in case
            // Already done when the map is running

            // double currentTime = Math.Max(0, (Attempt.Progress - Attempt.Settings.LocalOffset) / 1000.0f);

            // if (Attempt.Map.AudioBuffer != null && SoundManager.Song.Playing)
            // {
            // 	double desyncOffsetTime = Math.Abs(currentTime - SoundManager.Song.GetPlaybackPosition());

            // 	if (desyncOffsetTime > 0.05f)
            // 	{
            // 		Logger.Log($"[color=yellow]Desync detected! Offset by [b]{desyncOffsetTime:F5} seconds![/b][/color]");
            // 		SoundManager.Song.Seek((float)currentTime);
            // 	}
            // }

            Input.MouseMode =
                attempt.IsReplay && game.ReplayManager.ViewerVisible ? Input.MouseModeEnum.Visible
                : attempt.Settings.AbsoluteInput ? Input.MouseModeEnum.ConfinedHidden
                : Input.MouseModeEnum.Captured;
        }

        Tween tween = CreateTween();
        tween
            .TweenProperty(this, "modulate", Color.Color8(255, 255, 255, (byte)(Shown ? 255 : 0)), instant ? 0 : 0.25)
            .SetTrans(Tween.TransitionType.Quad);
        tween.TweenCallback(
            Callable.From(() =>
            {
                Visible = Shown;
            })
        );
        tween.Play();
    }

    public void HideMenu(bool instant = false)
    {
        ShowMenu(false, instant);
    }
}
