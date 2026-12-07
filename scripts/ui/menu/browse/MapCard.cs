using System;
using System.Globalization;
using System.Text;
using Godot;

/// <summary>
/// A map in the Browse menu's grid: its cover, the details over a blurred copy of it, and a strip on the right that
/// widens on hover to download the map, or delete it once it is installed
/// </summary>
public partial class MapCard : PanelContainer
{
    public const int HEIGHT = 120;

    private const int strip_width = 14;
    private const int strip_hover_width = 44;
    private const double hover_seconds = 0.15;
    private const int text_size = 14;

    private static readonly Color strip_color = new(0x394246ff);
    private static readonly Color installed_color = new(0x4ebf50ff);
    private static readonly Color muted_color = new(0xc8c8c8ff);
    private static readonly Color notable_start = new(0xffa5b1ff);
    private static readonly Color notable_end = new(0xff2846ff);

    private static readonly Shader blur_shader = GD.Load<Shader>("res://scripts/shaders/cover_blur.gdshader");
    private static readonly Texture2D download_icon = GD.Load<Texture2D>("res://user/skins/default/ui/buttons/import.png");
    private static readonly Texture2D delete_icon = GD.Load<Texture2D>("res://user/skins/default/ui/buttons/delete.png");

    private static ShaderMaterial blurMaterial;

    private TextureRect cover;
    private VBoxContainer sources;
    private TextureRect blurredCover;
    private ColorRect dim;
    private ColorRect strip;
    private Button action;
    private Label state;
    private StyleBoxFlat border;
    private Tween hoverTween;
    private bool hovered;

    public event Action Selected;

    /// <summary>
    /// The card was double-clicked
    /// </summary>
    public event Action Activated;

    /// <summary>
    /// The download or delete button on the right was pressed
    /// </summary>
    public event Action ActionPressed;

    public Texture2D Cover => cover.Texture;

    /// <summary>
    /// Covers load when a card comes near the visible part of the list
    /// </summary>
    public bool CoverRequested { get; set; }

    /// <param name="showSource">Show which server the map is from</param>
    public static MapCard Create(OnlineMap map, bool showSource)
    {
        var card = new MapCard();
        card.build(map);

        if (showSource)
        {
            card.AddSource(map.Source);
        }

        return card;
    }

    /// <summary>
    /// Adds a server's badge to the corner of the cover
    /// </summary>
    public void AddSource(MapSource source)
    {
        PanelContainer badge = pill(MapSources.NameOf(source), MapSources.ColorOf(source));
        badge.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        sources.AddChild(badge);
    }

    public void SetCover(Texture2D texture)
    {
        cover.Texture = texture;
        blurredCover.Texture = texture;
    }

    /// <param name="status">Progress of a running download, or null</param>
    public void SetState(string status, bool installed)
    {
        state.Text = status ?? (installed ? "In library" : "");
        strip.Color = installed ? installed_color : strip_color;
        action.Icon = installed ? delete_icon : download_icon;
        action.TooltipText = installed ? "Delete from library" : "Download";
        action.Disabled = status != null;
    }

    public void SetSelected(bool selected) => border.SetBorderWidthAll(selected ? 2 : 0);

    private void build(OnlineMap map)
    {
        CustomMinimumSize = new(0, HEIGHT);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        Color difficultyColor = Constants.DIFFICULTY_COLORS[map.Difficulty];

        // Everything in here is cut to the rounded corners
        var clip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, ClipChildren = ClipChildrenMode.AndDraw };
        clip.AddThemeStyleboxOverride("panel", rounded(new(0x23292cff), 10));
        AddChild(clip);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 0);
        clip.AddChild(row);

        cover = coverRect();
        cover.CustomMinimumSize = new(HEIGHT, HEIGHT);
        row.AddChild(cover);

        sources = new VBoxContainer
        {
            Name = "Sources",
            Position = new(6, 6),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        sources.AddThemeConstantOverride("separation", 3);
        cover.AddChild(sources);

        var body = new Control
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
            ClipContents = true,
        };
        row.AddChild(body);

        blurMaterial ??= new ShaderMaterial { Shader = blur_shader };
        blurredCover = coverRect();
        blurredCover.Material = blurMaterial;
        fill(body, blurredCover);

        dim = new ColorRect { Color = new(0.08f, 0.1f, 0.11f, 0.66f), MouseFilter = MouseFilterEnum.Ignore };
        fill(body, dim);

        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };

        foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
        {
            margin.AddThemeConstantOverride(side, side is "margin_left" or "margin_right" ? 12 : 8);
        }

        fill(body, margin);

        var text = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 0);
        margin.AddChild(text);

        text.AddChild(label(map.Title, 17, Colors.White));
        text.AddChild(map.Notable ? notableMapper(map.Owner) : label($"by {map.Owner}", text_size, muted_color));
        text.AddChild(label(map.DifficultyName, text_size, difficultyColor));

        var bottom = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill | SizeFlags.ShrinkEnd, MouseFilter = MouseFilterEnum.Ignore };
        bottom.AddThemeConstantOverride("separation", 6);
        text.AddChild(bottom);

        if (map.Status is not ("" or "UNRANKED"))
        {
            bottom.AddChild(pill(map.Status, new(0x00f23cff)));
        }

        if (map.Notable)
        {
            bottom.AddChild(pill("NOTABLE", new(0x009be7ff)));
        }

        if (map.Explicit)
        {
            bottom.AddChild(pill("EXPLICIT", new(0xff6b6bff)));
        }

        Label stats = label(describe(map), text_size, muted_color);
        stats.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bottom.AddChild(stats);

        state = label("", 13, new(0x8cff99ff));
        state.ClipText = false;
        state.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        bottom.AddChild(state);

        strip = new ColorRect
        {
            Color = strip_color,
            CustomMinimumSize = new(strip_width, 0),
            MouseFilter = MouseFilterEnum.Ignore,
            ClipContents = true,
        };
        row.AddChild(strip);

        // Pass keeps the card hovered while the mouse is over the button
        action = new Button
        {
            Name = "Action",
            Flat = true,
            FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Pass,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            IconAlignment = HorizontalAlignment.Center,
            ExpandIcon = true,
            Modulate = new(1, 1, 1, 0),
        };
        action.AddThemeStyleboxOverride("normal", actionStyle(0));
        action.AddThemeStyleboxOverride("disabled", actionStyle(0));
        action.AddThemeStyleboxOverride("hover", actionStyle(0.2f));
        action.AddThemeStyleboxOverride("pressed", actionStyle(0.35f));
        action.Pressed += () => ActionPressed?.Invoke();
        fill(strip, action);

        border = rounded(Colors.Transparent, 10);
        border.DrawCenter = false;
        border.BorderColor = new(1, 1, 1, 0.85f);

        var outline = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        outline.AddThemeStyleboxOverride("panel", border);
        AddChild(outline);

        if (string.IsNullOrEmpty(map.Cover))
        {
            cover.SelfModulate = difficultyColor;
            blurredCover.SelfModulate = difficultyColor;
        }

        MouseEntered += () => setHovered(true);
        MouseExited += () => setHovered(false);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mouse)
        {
            return;
        }

        AcceptEvent();

        if (mouse.DoubleClick)
        {
            Activated?.Invoke();
        }
        else
        {
            Selected?.Invoke();
        }
    }

    private void setHovered(bool hover)
    {
        if (hovered == hover || !IsInsideTree())
        {
            return;
        }

        hovered = hover;

        hoverTween?.Kill();
        hoverTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out).SetParallel();
        hoverTween.TweenProperty(strip, "custom_minimum_size:x", hover ? strip_hover_width : strip_width, hover_seconds);
        hoverTween.TweenProperty(action, "modulate:a", hover ? 1f : 0f, hover_seconds);
        hoverTween.TweenProperty(dim, "color:a", hover ? 0.5f : 0.66f, hover_seconds);
    }

    private static string describe(OnlineMap map)
    {
        var text = new StringBuilder(util.String.FormatTime(map.Length / 1000));

        if (map.Stars is double stars)
        {
            text.Append("  •  ").Append(stars.ToString("0.00", CultureInfo.InvariantCulture)).Append('★');
        }

        if (map.Notes is int notes)
        {
            text.Append("  •  ").Append(notes.ToString("N0", CultureInfo.InvariantCulture)).Append(" notes");
        }

        if (map.Plays is int plays)
        {
            text.Append("  •  ").Append(plays.ToString("N0", CultureInfo.InvariantCulture)).Append(plays == 1 ? " play" : " plays");
        }

        return text.ToString();
    }

    private static Control notableMapper(string name)
    {
        var text = new StringBuilder("by ");
        int[] characters = StringInfo.ParseCombiningCharacters(name);

        for (int i = 0; i < characters.Length; i++)
        {
            string character = StringInfo.GetNextTextElement(name, characters[i]);
            Color color = notable_start.Lerp(notable_end, characters.Length > 1 ? i / (characters.Length - 1f) : 1);

            text.Append("[color=#").Append(color.ToHtml(false)).Append(']');
            text.Append(character == "[" ? "[lb]" : character).Append("[/color]");
        }

        // A rich text label can't shrink below its text, so a long name is cut off by the box around it instead
        var box = new Control
        {
            CustomMinimumSize = new(0, 20),
            MouseFilter = MouseFilterEnum.Ignore,
            ClipContents = true,
        };

        var label = new RichTextLabel
        {
            BbcodeEnabled = true,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            Text = text.ToString(),
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("normal_font_size", text_size);
        label.AddThemeColorOverride("default_color", muted_color);
        fill(box, label);

        return box;
    }

    private static Label label(string text, int size, Color color)
    {
        var label = new Label
        {
            Text = text,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", new(0, 0, 0, 0.4f));

        return label;
    }

    private static PanelContainer pill(string text, Color color)
    {
        StyleBoxFlat style = rounded(color, 10);
        style.ContentMarginLeft = 8;
        style.ContentMarginRight = 8;

        var pill = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        pill.AddThemeStyleboxOverride("panel", style);

        Label content = label(text, 11, new(0x23292cff));
        content.ClipText = false;
        content.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        content.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        pill.AddChild(content);

        return pill;
    }

    private static TextureRect coverRect() =>
        new()
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Texture = Map.DefaultCover,
            MouseFilter = MouseFilterEnum.Ignore,
        };

    private static StyleBoxFlat rounded(Color color, int radius)
    {
        var style = new StyleBoxFlat { BgColor = color };
        style.SetCornerRadiusAll(radius);

        return style;
    }

    private static StyleBoxFlat actionStyle(float alpha)
    {
        StyleBoxFlat style = rounded(new(1, 1, 1, alpha), 0);
        style.SetContentMarginAll(11);

        return style;
    }

    private static void fill(Control parent, Control child)
    {
        parent.AddChild(child);
        child.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }
}
