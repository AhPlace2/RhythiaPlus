using Godot;

/// <summary>
/// A short "now playing" card with the song's cover, shown on the Home tab whenever a new jukebox song starts
/// </summary>
public partial class NowPlayingPopup : PanelContainer
{
    public static NowPlayingPopup Instance;

    private const float cover_size = 240;
    private const float screen_margin = 24;
    private const float slide_distance = 40;
    private const float hold_seconds = 4;

    private MainMenu menu;
    private TextureRect cover;
    private Label title;
    private Label mappers;
    private Tween tween;

    /// <summary>
    /// The map the card currently shows
    /// </summary>
    public Map Map { get; private set; }

    /// <summary>
    /// The cover the card shows, or null for a map without one
    /// </summary>
    public Texture2D CoverTexture => cover?.Texture;

    public NowPlayingPopup(MainMenu menu)
    {
        this.menu = menu;
    }

    public NowPlayingPopup() { }

    public override void _Ready()
    {
        Instance = this;
        Name = "NowPlayingPopup";
        Visible = false;
        ZIndex = 5;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        TooltipText = "Open in Play";

        StyleBoxFlat style = new()
        {
            BgColor = new(0, 0, 0, 0.78f),
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 12,
            ContentMarginBottom = 12,
        };
        style.SetCornerRadiusAll(10);
        AddThemeStyleboxOverride("panel", style);

        VBoxContainer box = new() { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        AddChild(box);

        cover = new()
        {
            CustomMinimumSize = new(cover_size, cover_size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        box.AddChild(cover);

        Label heading = label("NOW PLAYING", 13, 0.6f);
        heading.AddThemeConstantOverride("line_spacing", 0);
        box.AddChild(heading);

        title = label("", 22, 1);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.MaxLinesVisible = 2;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        box.AddChild(title);

        mappers = label("", 16, 0.7f);
        mappers.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        box.AddChild(mappers);

        GuiInput += @event =>
        {
            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && Map != null)
            {
                AcceptEvent();
                Map selected = Map;
                hide();
                MapList.Instance.Select(selected, false);
            }
        };

        // Scenes are cached: the menu leaves the tree for every song and comes back, but _Ready runs only once
        SoundManager.Instance.JukeboxPlayed += onPlayed;
        TreeEntered += () =>
        {
            Instance = this;
            SoundManager.Instance.JukeboxPlayed += onPlayed;
        };

        // The first song can start before the menu exists; show it if it has only just begun
        if (SoundManager.Map != null && SoundManager.Song.Playing && SoundManager.Song.GetPlaybackPosition() < 3)
        {
            Callable.From(() => onPlayed(SoundManager.Map)).CallDeferred();
        }
    }

    public override void _ExitTree()
    {
        SoundManager.Instance.JukeboxPlayed -= onPlayed;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    public override void _Process(double delta)
    {
        if (Visible && !onHome())
        {
            hide();
        }
    }

    private bool onHome() => menu != null && IsInstanceValid(menu) && menu.CurrentMenu == menu.HomeMenu;

    private void onPlayed(Map map)
    {
        if (map == null || !onHome())
        {
            return;
        }

        ShowFor(map);
    }

    /// <summary>
    /// Slides the card in for <paramref name="map"/>, holds it, then fades it out
    /// </summary>
    public void ShowFor(Map map)
    {
        Map = map;
        CoverLoader.Load(map, () => IsInstanceValid(this) && IsInsideTree() && onHome() && Map == map, texture => slideIn(map, texture));
    }

    private void slideIn(Map map, Texture2D texture)
    {
        bool hasCover = texture != null && texture != Map.DefaultCover;
        cover.Texture = hasCover ? texture : null;
        cover.Visible = hasCover;
        title.Text = map.PrettyTitle;
        mappers.Text = string.IsNullOrEmpty(map.PrettyMappers) ? "" : $"by {map.PrettyMappers}";
        mappers.Visible = mappers.Text != "";

        float width = cover_size + 24;
        title.CustomMinimumSize = new(cover_size, 0);
        mappers.CustomMinimumSize = new(cover_size, 0);
        Size = new(width, 0);
        ResetSize();

        float top = (menu?.TopBar?.Size.Y ?? 48) + 16;
        Vector2 target = new(GetViewportRect().Size.X - Size.X - screen_margin, top);

        tween?.Kill();
        Visible = true;
        Position = target + Vector2.Right * slide_distance;
        Modulate = Colors.Transparent;

        tween = CreateTween();
        tween.SetParallel();
        tween.TweenProperty(this, "position", target, 0.35).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "modulate", Colors.White, 0.35);
        tween.Chain().TweenInterval(hold_seconds);
        tween.Chain().TweenProperty(this, "modulate", Colors.Transparent, 0.6);
        tween
            .Parallel()
            .TweenProperty(this, "position", target + Vector2.Right * slide_distance, 0.6)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.Chain().TweenCallback(Callable.From(() => Visible = false));
    }

    private void hide()
    {
        tween?.Kill();
        Visible = false;
    }

    private static Label label(string text, int size, float alpha)
    {
        Label label = new()
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new(1, 1, 1, alpha),
        };
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }
}
