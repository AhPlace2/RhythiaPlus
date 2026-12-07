using System.Collections.Generic;
using Godot;

/// <summary>
/// A skin's background behind gameplay: its pictures and video laid over each other like stickers (see
/// <see cref="SkinStyle.Backgrounds"/>), and the moving shapes the skin draws over them (see
/// <see cref="SkinStyle.Chevrons"/> and <see cref="SkinStyle.Rays"/>): arrows that travel out from the playfield and
/// light rays that slowly turn. Sizes are in pixels of a 1080 pixel high screen, the way skin packs give them.
/// <para>
/// The screen part is drawn in 2D and mixed with what is behind it as the screen shows colors (sRGB), like Steam
/// Rhythia does. Mixing light values, as a 3D scene does, would make a faint ray or a see-through picture over a dark
/// space several times brighter. Pictures placed in the game's space stand next to the playfield instead.
/// </para>
/// </summary>
public partial class BackgroundEffects : MeshInstance3D
{
    /// <summary>
    /// Far behind the playfield, in front of nothing but the space's own scenery
    /// </summary>
    public const float DISTANCE = 2000;

    /// <summary>
    /// Depth of pictures placed in the space, just behind the playfield so notes pass in front of them
    /// </summary>
    private const float space_depth = -0.05f;

    private const string display_shader_code = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled, fog_disabled;

        // Drawn in 2D: colors as the screen shows them, and premultiplied by their opacity
        uniform sampler2D layers : filter_linear;
        uniform sampler2D behind : hint_screen_texture, filter_nearest;

        // The space drawn somewhere else, as the screen shows it, to use instead of what is behind
        uniform bool use_space_view = false;
        uniform sampler2D space_view : filter_linear;

        // The skin's background color under everything, and how strongly the space's scenery (tunnel, grid) lights
        // up over it and the pictures, as the skin's background effects do
        uniform bool filled = false;
        uniform vec3 fill = vec3(0.0);
        uniform float space_opacity = 0.0;

        vec3 to_screen(vec3 light) {
            light = max(light, vec3(0.0));
            return mix(light * 12.92, 1.055 * pow(light, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), light));
        }

        vec3 to_light(vec3 screen) {
            return mix(screen / 12.92, pow((screen + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), screen));
        }

        void fragment() {
            vec4 top = texture(layers, SCREEN_UV);
            vec3 below = use_space_view ? texture(space_view, SCREEN_UV).rgb : to_screen(texture(behind, SCREEN_UV).rgb);
            vec3 shown = filled
                ? clamp(top.rgb + fill * (1.0 - top.a) + below * space_opacity, 0.0, 1.0)
                : top.rgb + below * (1.0 - top.a);
            ALBEDO = to_light(shown);
            ALPHA = 1.0;
        }
        """;

    private const string layer_shader_code = $$"""
        shader_type canvas_item;

        {{VideoBackground.SHADER_CODE}}

        // Part of the picture that shows in the box, around its middle: below 1 cuts it off, above 1 leaves room
        uniform vec2 shown = vec2(1.0);
        uniform bool flip = false;
        uniform vec4 tint = vec4(1.0);

        void fragment() {
            vec2 uv = (UV - 0.5) * shown + 0.5;
            uv.x = flip ? 1.0 - uv.x : uv.x;

            if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
                discard;
            }

            uv = is_video ? video_uv(uv) : uv;
            vec4 color = texture(TEXTURE, uv);
            COLOR = (is_video ? vec4(video_color(color.r, uv), 1.0) : color) * tint;
        }
        """;

    private const string shapes_shader_code = """
        shader_type canvas_item;

        uniform vec4 accent = vec4(1.0);
        uniform vec2 view = vec2(1920.0, 1080.0);
        uniform float time_offset = 0.0;

        uniform bool chevrons = false;
        uniform float chevron_opacity = 0.25;
        uniform float chevron_width = 12.0;
        uniform float chevron_gap = 1250.0;
        uniform float chevron_speed = 0.7;
        uniform float chevron_small = 430.0;
        uniform float chevron_large = 435.0;

        uniform bool rays = false;
        uniform float rays_intensity = 0.4;
        uniform float rays_opacity = 0.2;
        uniform float rays_width = 12.0;

        void fragment() {
            vec2 p = (UV - 0.5) * view * vec2(1.0, -1.0);
            float t = TIME - time_offset;
            float alpha = 0.0;

            if (rays) {
                // Rays the given number of degrees wide, turning slowly; intensity makes them wider and brighter
                float count = max(1.0, floor(180.0 / max(rays_width, 1.0)));
                float wave = 0.5 + 0.5 * cos(atan(p.y, p.x) * count + t * 0.15);
                float ray = smoothstep(1.0 - clamp(rays_intensity, 0.05, 1.0), 1.0, wave);
                float fade = 1.0 - smoothstep(0.0, view.x * 0.65, length(p));
                alpha = max(alpha, ray * clamp(rays_opacity, 0.0, 1.0) * (0.35 + 0.65 * fade));
            }

            if (chevrons) {
                // Arrows pointing away from the middle on both sides, small and large in turn, moving outward and
                // kept out of a gap in the middle. Where |x| + |y| is the same, points form an arrow.
                float size = max(1.0, (chevron_small + chevron_large) * 0.5);
                float along = abs(p.x) + abs(p.y) - t * chevron_speed * 240.0;
                float half_height = (mod(floor(along / size), 2.0) < 1.0 ? chevron_small : chevron_large) * 0.5;
                float stroke = 1.0 - smoothstep(chevron_width * 0.5 - 1.0, chevron_width * 0.5 + 1.0, abs(mod(along, size) - size * 0.5));
                float inside = step(abs(p.y), half_height) * smoothstep(chevron_gap * 0.5, chevron_gap * 0.5 + size * 0.5, abs(p.x));
                alpha = max(alpha, stroke * inside * clamp(chevron_opacity, 0.0, 1.0));
            }

            COLOR = vec4(accent.rgb, alpha * accent.a);
        }
        """;

    private const string space_shader_code = $$"""
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled;

        {{VideoBackground.SHADER_CODE}}

        uniform sampler2D picture : source_color, filter_linear_mipmap;
        uniform sampler2D video_y : filter_linear, repeat_disable;
        uniform vec2 shown = vec2(1.0);
        uniform bool flip = false;
        uniform vec4 tint : source_color = vec4(1.0);

        void fragment() {
            vec2 uv = (UV - 0.5) * shown + 0.5;
            uv.x = flip ? 1.0 - uv.x : uv.x;

            if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
                discard;
            }

            vec4 color = texture(picture, uv);

            if (is_video) {
                uv = video_uv(uv);
                vec3 screen = video_color(texture(video_y, uv).r, uv);
                color = vec4(mix(screen / 12.92, pow((screen + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), screen)), 1.0);
            }

            color *= tint;
            ALBEDO = color.rgb;
            ALPHA = color.a;
        }
        """;

    private static Shader displayShader;
    private static Shader layerShader;
    private static Shader shapesShader;
    private static Shader spaceShader;

    private readonly SubViewport screen;
    private readonly Control screenRoot;
    private readonly ShaderMaterial shapes;
    private readonly ShaderMaterial display;
    private readonly List<Node3D> spacePictures = [];
    private SkinStyle style;
    private Runner runner;
    private ShaderMaterial mapVideoMaterial;

    /// <summary>
    /// Pictures shown on the screen, and in the space
    /// </summary>
    public int ScreenLayers { get; private set; }
    public int SpaceLayers => spacePictures.Count;

    /// <summary>
    /// The skin's playing video when the background has one, else null
    /// </summary>
    public VideoBackground Video { get; private set; }

    /// <summary>
    /// The map's own video when it is shown instead of the skin's background, else null
    /// </summary>
    public VideoBackground MapVideo { get; private set; }

    /// <summary>
    /// True when the current skin has a background: pictures, a video or moving shapes
    /// </summary>
    public static bool Wanted(SkinProfile skin) =>
        skin.BackgroundLayers.Count > 0 || skin.Style.Chevrons || skin.Style.Rays || skin.Style.BackgroundColor != null;

    public BackgroundEffects()
    {
        Name = "BackgroundEffects";
        CastShadow = ShadowCastingSetting.Off;
        Position = new(0, 0, -DISTANCE);
        displayShader ??= new Shader { Code = display_shader_code };
        layerShader ??= new Shader { Code = layer_shader_code };
        shapesShader ??= new Shader { Code = shapes_shader_code };
        spaceShader ??= new Shader { Code = space_shader_code };

        screen = new SubViewport
        {
            Name = "Screen",
            TransparentBg = true,
            Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        screenRoot = new Control { Name = "Layers" };
        screen.AddChild(screenRoot);
        AddChild(screen);

        shapes = new ShaderMaterial { Shader = shapesShader };

        // Drawn first among see-through objects and without depth test: it covers the space's 3D scenery (like a
        // background in Steam Rhythia) but stays under the playfield, notes and HUD
        display = new ShaderMaterial { Shader = displayShader, RenderPriority = (int)Material.RenderPriorityMin };
        display.SetShaderParameter("layers", screen.GetTexture());
        MaterialOverride = display;
        Mesh = new QuadMesh();
    }

    /// <summary>
    /// Shows the current skin's background for a game seen with the field of view <paramref name="fov"/> in a view of
    /// <paramref name="view"/> pixels. <paramref name="video"/> is the skin's playing video, or null.
    /// Pictures placed in the space go in <paramref name="playfield"/>, which has the notes' units. Without a
    /// <paramref name="runner"/>, the accent follows the hits passed to <see cref="NoteHit"/>.
    /// <para>
    /// With a <paramref name="screenAspect"/>, pictures and shapes are laid out for a screen of that shape as high as
    /// the view and cut off at the sides, so a narrower view (the settings preview) shows the middle of what the game
    /// window shows, rather than the skin's boxes squeezed to the view's own shape.
    /// </para>
    /// <para>
    /// A <paramref name="mapVideo"/> fills the screen in place of the skin's background, as dark as
    /// <see cref="ShowMapVideo"/> says.
    /// </para>
    /// </summary>
    public void Setup(
        Runner runner,
        float fov,
        Vector2 view,
        VideoBackground video,
        Node3D playfield,
        float screenAspect = 0,
        VideoBackground mapVideo = null
    )
    {
        this.runner = runner;
        SkinProfile skin = SkinManager.Instance.Skin;
        style = skin.Style;
        Video = video;
        MapVideo = mapVideo;
        mapVideoMaterial = null;

        view = new(Mathf.Max(view.X, 16), Mathf.Max(view.Y, 9));

        // The quad covers the whole view; it shows the 2D drawing pixel for pixel
        float height = 2 * DISTANCE * Mathf.Tan(Mathf.DegToRad(fov) / 2);
        ((QuadMesh)Mesh).Size = new Vector2(height * view.X / view.Y, height) * 1.05f;

        screen.Size = (Vector2I)view;

        Vector2 layout = screenAspect > 0 ? new(Mathf.Max(view.X, view.Y * screenAspect), view.Y) : view;
        screenRoot.Size = layout;
        screenRoot.Position = (view - layout) / 2;

        foreach (Node child in screenRoot.GetChildren())
        {
            screenRoot.RemoveChild(child);
            child.QueueFree();
        }

        foreach (Node3D picture in spacePictures)
        {
            picture.GetParent()?.RemoveChild(picture);
            picture.QueueFree();
        }

        spacePictures.Clear();
        ScreenLayers = 0;

        if (mapVideo != null)
        {
            mapVideoMaterial = addScreenPicture(new BackgroundLayer { File = BackgroundLayer.VIDEO }, mapVideo.Texture, layout, mapVideo);
        }
        else
        {
            foreach ((BackgroundLayer layer, ImageTexture picture) in skin.BackgroundLayers)
            {
                VideoBackground playing = layer.File == BackgroundLayer.VIDEO ? video : null;
                Texture2D texture = playing?.Texture ?? picture;

                if (texture == null || texture.GetWidth() == 0 || texture.GetHeight() == 0 || layer.Opacity <= 0)
                {
                    continue;
                }

                if (layer.InSpace)
                {
                    addSpacePicture(layer, texture, playfield, playing);
                }
                else
                {
                    addScreenPicture(layer, texture, layout, playing);
                }
            }

            addShapes(layout);
        }

        setAccent(accentColor());

        // Like Steam Rhythia, the skin's color fills the screen behind its pictures, while the game shows the skin's
        // own space; a space the player picked stays visible
        Color? fill = SkinStyle.ParseColor(style.BackgroundColor);
        bool filled = mapVideo == null && fill != null && SettingsManager.Instance.Settings.GameSpace.Value == "skin";
        display.SetShaderParameter("filled", filled);
        display.SetShaderParameter("fill", fill is Color color ? new Vector3(color.R, color.G, color.B) : Vector3.Zero);
        display.SetShaderParameter("space_opacity", (float)style.SpaceOpacity);

        if (runner != null)
        {
            runner.HitResultChanged -= onHit;

            if (style.AccentFromHitNote)
            {
                runner.HitResultChanged += onHit;
            }
        }
    }

    public override void _ExitTree()
    {
        runner?.HitResultChanged -= onHit;

        foreach (Node3D picture in spacePictures)
        {
            if (IsInstanceValid(picture))
            {
                picture.QueueFree();
            }
        }

        spacePictures.Clear();
    }

    /// <summary>
    /// How much of a picture of <paramref name="picture"/> pixels shows across and down a box of <paramref name="box"/>,
    /// for the layer's <see cref="BackgroundLayer.Fit"/>: below 1 cuts off, above 1 leaves empty room
    /// </summary>
    private static Vector2 shownPart(string fit, Vector2 picture, Vector2 box)
    {
        if (fit == "stretch" || box.X <= 0 || box.Y <= 0)
        {
            return Vector2.One;
        }

        float boxAspect = box.X / box.Y;
        float pictureAspect = picture.X / picture.Y;
        float ratio = boxAspect / pictureAspect;

        // Cover: the picture fills the box and the longer way is cut; contain: the shorter way gets room
        bool cover = fit != "contain";

        return ratio > 1 == cover ? new Vector2(1, 1 / ratio) : new Vector2(ratio, 1);
    }

    private static Color tintOf(BackgroundLayer layer)
    {
        Color tint = SkinStyle.ParseColor(layer.Tint) ?? Colors.White;
        tint.A = (float)Mathf.Clamp(layer.Opacity, 0, 1);

        return tint;
    }

    private ShaderMaterial addScreenPicture(BackgroundLayer layer, Texture2D texture, Vector2 view, VideoBackground video)
    {
        Vector2 box = new((float)layer.Width * view.X, (float)layer.Height * view.Y);
        Vector2 center = new((float)layer.CenterX * view.X, (float)layer.CenterY * view.Y);
        var material = new ShaderMaterial { Shader = layerShader };
        material.SetShaderParameter("shown", shownPart(layer.Fit, video?.Size ?? texture.GetSize(), box));
        material.SetShaderParameter("flip", layer.Flip);
        material.SetShaderParameter("tint", tintOf(layer));
        video?.Apply(material);

        var rect = new TextureRect
        {
            Name = $"Layer{ScreenLayers}",
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = box,
            Position = center - box / 2,
            PivotOffset = box / 2,
            RotationDegrees = (float)layer.Rotation,
            Material = material,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = video != null ? CanvasItem.TextureFilterEnum.Linear : CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };

        screenRoot.AddChild(rect);
        ScreenLayers++;

        return material;
    }

    private void addSpacePicture(BackgroundLayer layer, Texture2D texture, Node3D playfield, VideoBackground video)
    {
        if (playfield == null)
        {
            return;
        }

        Vector2 size = new((float)layer.SpaceWidth, (float)layer.SpaceHeight);
        var material = new ShaderMaterial { Shader = spaceShader };
        material.SetShaderParameter(video != null ? "video_y" : "picture", texture);
        material.SetShaderParameter("shown", shownPart(layer.Fit, video?.Size ?? texture.GetSize(), size));
        video?.Apply(material);
        material.SetShaderParameter("flip", layer.Flip);
        material.SetShaderParameter("tint", tintOf(layer));

        var picture = new MeshInstance3D
        {
            Name = $"SpacePicture{spacePictures.Count}",
            Mesh = new QuadMesh { Size = size },
            MaterialOverride = material,
            CastShadow = ShadowCastingSetting.Off,
            Position = new((float)layer.SpaceX, (float)layer.SpaceY, space_depth),
            Rotation = new(0, 0, -Mathf.DegToRad((float)layer.Rotation)),
        };

        playfield.AddChild(picture);
        spacePictures.Add(picture);
    }

    private void addShapes(Vector2 view)
    {
        if (!style.Chevrons && !style.Rays)
        {
            return;
        }

        shapes.SetShaderParameter("view", new Vector2(1080 * view.X / view.Y, 1080));
        shapes.SetShaderParameter("time_offset", (float)(Time.GetTicksMsec() / 1000.0));
        shapes.SetShaderParameter("chevrons", style.Chevrons);
        shapes.SetShaderParameter("chevron_opacity", (float)style.ChevronOpacity);
        shapes.SetShaderParameter("chevron_width", (float)style.ChevronWidth);
        shapes.SetShaderParameter("chevron_gap", (float)style.ChevronGap);
        shapes.SetShaderParameter("chevron_speed", (float)style.ChevronSpeed);
        shapes.SetShaderParameter("chevron_small", (float)style.ChevronSmallSize);
        shapes.SetShaderParameter("chevron_large", (float)style.ChevronLargeSize);
        shapes.SetShaderParameter("rays", style.Rays);
        shapes.SetShaderParameter("rays_intensity", (float)style.RaysIntensity);
        shapes.SetShaderParameter("rays_opacity", (float)style.RaysOpacity);
        shapes.SetShaderParameter("rays_width", (float)style.RaysWidth);

        var rect = new ColorRect
        {
            Name = "Shapes",
            Size = view,
            Material = shapes,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

        screenRoot.AddChild(rect);
    }

    /// <summary>
    /// The skin's accent color, or white when it has none or it is black
    /// </summary>
    private Color accentColor()
    {
        Color? accent = SkinStyle.ParseColor(style.AccentColor);

        return accent is Color color && color.V > 0.02f ? color : Colors.White;
    }

    /// <summary>
    /// Shows the map's video this bright and this opaque, both from 0 to 1. The space shows through it.
    /// </summary>
    public void ShowMapVideo(float brightness, float opacity) =>
        mapVideoMaterial?.SetShaderParameter("tint", new Color(brightness, brightness, brightness, opacity));

    private void setAccent(Color color) => shapes.SetShaderParameter("accent", color);

    /// <summary>
    /// Shows the space drawn into <paramref name="view"/> under the background, instead of the scene behind it; null
    /// to show the scene behind again
    /// </summary>
    public void ShowSpace(Texture2D view)
    {
        display.SetShaderParameter("use_space_view", view != null);
        display.SetShaderParameter("space_view", view);
    }

    /// <summary>
    /// A note of <paramref name="color"/> was hit: the shapes take its color when the skin wants that
    /// </summary>
    public void NoteHit(Color color)
    {
        if (style?.AccentFromHitNote == true)
        {
            setAccent(color);
        }
    }

    private void onHit(int noteIndex, HitResult result)
    {
        if (result != HitResult.Hit || runner?.Attempt == null)
        {
            return;
        }

        Color[] colors = SkinManager.Instance.Skin.NoteColors;

        if (colors.Length > 0)
        {
            setAccent(colors[runner.Attempt.Map.Notes[noteIndex].Index % colors.Length]);
        }
    }
}
