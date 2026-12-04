using Godot;

/// <summary>
/// Moving shapes a skin draws over its background (see <see cref="SkinStyle.Chevrons"/> and <see cref="SkinStyle.Rays"/>):
/// arrows that travel out from the playfield and light rays that slowly turn. Sizes are in pixels of a 1080 pixel high
/// screen, the way skin packs give them.
/// </summary>
public partial class BackgroundEffects : MeshInstance3D
{
    /// <summary>
    /// Just in front of the background picture, behind everything else
    /// </summary>
    public const float DISTANCE = 1900;

    private const string shader_code = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled, fog_disabled;

        uniform vec4 accent : source_color = vec4(1.0);
        uniform float aspect = 1.7778;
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
            vec2 p = (UV - 0.5) * vec2(aspect, 1.0) * 1080.0;
            float t = TIME - time_offset;
            float alpha = 0.0;

            if (rays) {
                // Rays the given number of degrees wide, turning slowly; intensity makes them wider and brighter
                float count = max(1.0, floor(180.0 / max(rays_width, 1.0)));
                float wave = 0.5 + 0.5 * cos(atan(p.y, p.x) * count + t * 0.15);
                float ray = smoothstep(1.0 - clamp(rays_intensity, 0.05, 1.0), 1.0, wave);
                float fade = 1.0 - smoothstep(0.0, 1080.0 * aspect * 0.65, length(p));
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

            ALBEDO = accent.rgb;
            ALPHA = alpha * accent.a;
        }
        """;

    private static Shader shader;
    private ShaderMaterial material;
    private SkinStyle style;
    private Runner runner;

    /// <summary>
    /// True when the current skin has any background effect
    /// </summary>
    public static bool Wanted(SkinStyle style) => style.Chevrons || style.Rays;

    public BackgroundEffects()
    {
        Name = "BackgroundEffects";
        CastShadow = ShadowCastingSetting.Off;
        Position = new(0, 0, -DISTANCE);
        shader ??= new Shader { Code = shader_code };
        material = new ShaderMaterial { Shader = shader, RenderPriority = (int)Material.RenderPriorityMin + 1 };
        MaterialOverride = material;
        Mesh = new QuadMesh();
    }

    public void Setup(Runner runner, float fov, Vector2 view)
    {
        this.runner = runner;
        style = SkinManager.Instance.Skin.Style;

        float height = 2 * DISTANCE * Mathf.Tan(Mathf.DegToRad(fov) / 2);
        float aspect = view.Y > 0 ? view.X / view.Y : 16f / 9;

        // A little larger than the view, for camera parallax
        ((QuadMesh)Mesh).Size = new Vector2(height * aspect, height) * 1.15f;

        material.SetShaderParameter("aspect", aspect);
        material.SetShaderParameter("time_offset", (float)(Time.GetTicksMsec() / 1000.0));
        material.SetShaderParameter("chevrons", style.Chevrons);
        material.SetShaderParameter("chevron_opacity", (float)style.ChevronOpacity);
        material.SetShaderParameter("chevron_width", (float)style.ChevronWidth);
        material.SetShaderParameter("chevron_gap", (float)style.ChevronGap);
        material.SetShaderParameter("chevron_speed", (float)style.ChevronSpeed);
        material.SetShaderParameter("chevron_small", (float)style.ChevronSmallSize);
        material.SetShaderParameter("chevron_large", (float)style.ChevronLargeSize);
        material.SetShaderParameter("rays", style.Rays);
        material.SetShaderParameter("rays_intensity", (float)style.RaysIntensity);
        material.SetShaderParameter("rays_opacity", (float)style.RaysOpacity);
        material.SetShaderParameter("rays_width", (float)style.RaysWidth);
        setAccent(accentColor());

        runner.HitResultChanged -= onHit;

        if (style.AccentFromHitNote)
        {
            runner.HitResultChanged += onHit;
        }
    }

    public override void _ExitTree()
    {
        runner?.HitResultChanged -= onHit;
    }

    /// <summary>
    /// The skin's accent color, or white when it has none or it is black
    /// </summary>
    private Color accentColor()
    {
        Color? accent = SkinStyle.ParseColor(style.AccentColor);

        return accent is Color color && color.V > 0.02f ? color : Colors.White;
    }

    private void setAccent(Color color) => material.SetShaderParameter("accent", color);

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
