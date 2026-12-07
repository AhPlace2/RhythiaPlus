using System;
using Godot;

/// <summary>
/// Jukebox UI controls. The jukebox songs are handled in <see cref="SoundManager"/>
/// </summary>
public partial class JukeboxPanel : Panel, ISkinnable
{
    public static JukeboxPanel Instance;

    public Map Map;

    private Label title;
    private TextureButton pauseButton;
    private TextureButton skipButton;
    private TextureButton rewindButton;
    private Button selectButton;
    private AudioSpectrum spectrum;
    private ShaderMaterial spectrumMaterial;
    private PanelContainer hoverCover;
    private TextureRect hoverCoverImage;
    private bool hoverWanted;
    private Tween hoverTween;

    private const float hover_cover_size = 200;
    private const float hover_slide = 24;

    public override void _Ready()
    {
        Instance = this;

        title = GetNode<Label>("Title");
        pauseButton = GetNode<TextureButton>("Pause");
        skipButton = GetNode<TextureButton>("Skip");
        rewindButton = GetNode<TextureButton>("Rewind");
        selectButton = title.GetNode<Button>("GoTo");
        spectrum = GetNode<AudioSpectrum>("Spectrum");
        spectrumMaterial = spectrum.Material as ShaderMaterial;

        pauseButton.Pressed += pause;
        skipButton.Pressed += skip;
        rewindButton.Pressed += rewind;
        selectButton.Pressed += select;

        foreach (TextureButton button in new TextureButton[] { pauseButton, skipButton, rewindButton })
        {
            button.MouseEntered += () =>
            {
                button.SelfModulate = Color.Color8(255, 255, 255);
            };
            button.MouseExited += () =>
            {
                button.SelfModulate = Color.Color8(255, 255, 255, 190);
            };
        }

        selectButton.MouseEntered += () =>
        {
            title.SelfModulate = Color.Color8(255, 255, 255);
            showHoverCover();
        };
        selectButton.MouseExited += () =>
        {
            title.SelfModulate = Color.Color8(255, 255, 255, 190);
            hideHoverCover();
        };

        setupHoverCover();

        if (SettingsManager.Instance.Settings.AutoplayJukebox)
        {
            pauseButton.TextureNormal = SkinManager.Instance.Skin.JukeboxPauseImage;
        }

        if (SoundManager.Map != null)
        {
            UpdateMap(SoundManager.Map);
        }

        UpdateSkin();

        SoundManager.Instance.JukeboxPlayed += UpdateMap;
        SoundManager.Instance.JukeboxEmpty += ClearMap;
        SkinManager.Instance.Loaded += UpdateSkin;
    }

    public override void _Process(double delta)
    {
        float progress = 0;

        if (SoundManager.Song.Stream != null)
        {
            progress = SoundManager.Song.GetPlaybackPosition() / (float)SoundManager.Song.Stream.GetLength();
        }

        spectrumMaterial.SetShaderParameter("progress", progress);
        spectrumMaterial.SetShaderParameter("margin", 1 - spectrum.Size.X / GetViewport().GetVisibleRect().Size.X);

        var skin = SkinManager.Instance.Skin;
        pauseButton.TextureNormal = SoundManager.IsJukeboxPaused() ? skin.JukeboxPlayImage : skin.JukeboxPauseImage;

        if (IsInstanceValid(hoverCover) && hoverCover.Visible && !onHome())
        {
            hideHoverCover();
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey eventKey && eventKey.Pressed)
        {
            switch (eventKey.Keycode)
            {
                case Key.Mediaplay:
                    pause();
                    break;
                case Key.Medianext:
                    skip();
                    break;
                case Key.Mediaprevious:
                    rewind();
                    break;
            }
        }
    }

    /// <summary>
    /// The cover that slides up above the song title while it is hovered on the Home tab
    /// </summary>
    public bool HoverCoverShown => IsInstanceValid(hoverCover) && hoverCover.Visible && hoverCover.Modulate.A > 0.5f;

    /// <summary>
    /// The hovered map has no cover, so the difficulty-coloured placeholder tile is shown
    /// </summary>
    public bool HoverCoverIsPlaceholder { get; private set; }

    private void setupHoverCover()
    {
        hoverCover = new()
        {
            Name = "HoverCover",
            Visible = false,
            ZIndex = 5,
            MouseFilter = MouseFilterEnum.Ignore,
        };

        StyleBoxFlat style = new()
        {
            BgColor = new(0, 0, 0, 0.78f),
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        };
        style.SetCornerRadiusAll(8);
        hoverCover.AddThemeStyleboxOverride("panel", style);

        hoverCoverImage = new()
        {
            CustomMinimumSize = new(hover_cover_size, hover_cover_size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hoverCover.AddChild(hoverCoverImage);

        // The jukebox bar clips its children, so the cover lives in the menu above it
        GetParent().CallDeferred(Node.MethodName.AddChild, hoverCover);
    }

    private static bool onHome() => SceneManager.Scene is MainMenu menu && menu.CurrentMenu == menu.HomeMenu;

    private void showHoverCover()
    {
        if (Map == null || !onHome())
        {
            return;
        }

        Map map = Map;
        hoverWanted = true;
        CoverLoader.Load(map, () => IsInstanceValid(this) && hoverWanted && onHome() && Map == map, slideUpHoverCover);
    }

    private void slideUpHoverCover(Texture2D cover)
    {
        HoverCoverIsPlaceholder = cover == null || cover == Map.DefaultCover;

        // Without a cover, use the same difficulty-tinted tile as the map info panel
        hoverCoverImage.Texture = HoverCoverIsPlaceholder ? SkinManager.Instance.Skin.MapInfoCoverBackgroundImage : cover;
        hoverCoverImage.SelfModulate = HoverCoverIsPlaceholder
            ? Constants.DIFFICULTY_COLORS[Math.Clamp(Map.Difficulty, 0, Constants.DIFFICULTY_COLORS.Length - 1)]
            : Colors.White;
        hoverCover.ResetSize();

        // Centred over the song title, just above the jukebox bar
        float x = selectButton.GlobalPosition.X + selectButton.Size.X / 2 - hoverCover.Size.X / 2;
        float screenWidth = GetViewportRect().Size.X;
        Vector2 target = new(Math.Clamp(x, 8, screenWidth - hoverCover.Size.X - 8), GlobalPosition.Y - hoverCover.Size.Y + 8);

        if (!hoverCover.Visible)
        {
            hoverCover.Position = target + Vector2.Down * hover_slide;
            hoverCover.Modulate = Colors.Transparent;
        }

        hoverCover.Visible = true;
        hoverTween?.Kill();
        hoverTween = CreateTween().SetParallel();
        hoverTween.TweenProperty(hoverCover, "position", target, 0.25).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        hoverTween.TweenProperty(hoverCover, "modulate", Colors.White, 0.2);
    }

    private void hideHoverCover()
    {
        hoverWanted = false;

        if (!hoverCover.Visible)
        {
            return;
        }

        Vector2 target = new(hoverCover.Position.X, GlobalPosition.Y - hoverCover.Size.Y + 8 + hover_slide);

        hoverTween?.Kill();
        hoverTween = CreateTween().SetParallel();
        hoverTween.TweenProperty(hoverCover, "position", target, 0.2).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        hoverTween.TweenProperty(hoverCover, "modulate", Colors.Transparent, 0.2);
        hoverTween.Chain().TweenCallback(Callable.From(() => hoverCover.Visible = false));
    }

    public void ClearMap()
    {
        title.Text = "";
        Map = null;
        selectButton.Disabled = true;
    }

    public void ShowMenuTheme()
    {
        title.Text = "Menu Theme";
        Map = null;
        selectButton.Disabled = true;
    }

    public void UpdateMap(Map map)
    {
        // This runs every frame while menu music plays
        bool changed = Map != map;
        Map = map;

        if (Map != null)
        {
            title.Text = map.PrettyTitle;
            selectButton.Disabled = false;

            // A new song while hovering swaps the cover
            if (changed && hoverCover?.Visible == true && selectButton.IsHovered())
            {
                showHoverCover();
            }
            pauseButton.TextureNormal = SkinManager.Instance.Skin.JukeboxPauseImage;
        }
    }

    public void UpdateSkin(SkinProfile skin = null)
    {
        skin ??= SkinManager.Instance.Skin;

        pauseButton.TextureNormal = SoundManager.IsJukeboxPaused() ? skin.JukeboxPlayImage : skin.JukeboxPauseImage;
        skipButton.TextureNormal = skin.JukeboxSkipImage;
        rewindButton.TextureNormal = skin.JukeboxSkipImage;
    }

    private void pause()
    {
        SoundManager.ToggleJukeboxPause();
        UpdateSkin();
    }

    private void skip()
    {
        if (!SettingsManager.Instance.Settings.AutoplayJukebox)
        {
            return;
        }

        SoundManager.JukeboxIndex++;
        SoundManager.PlayJukebox(SoundManager.JukeboxIndex);
    }

    private void rewind()
    {
        if (!SettingsManager.Instance.Settings.AutoplayJukebox)
        {
            return;
        }

        if (SoundManager.Song.GetPlaybackPosition() < 2)
        {
            SoundManager.JukeboxIndex--;
            SoundManager.PlayJukebox(SoundManager.JukeboxIndex);
        }
        else
        {
            SoundManager.Song.Seek(0);
        }
    }

    private void select()
    {
        if (Map == null)
        {
            return;
        }

        MapList.Instance.Select(Map, false);
    }
}
