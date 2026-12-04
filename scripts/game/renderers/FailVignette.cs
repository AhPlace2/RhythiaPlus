using System;
using Godot;

/// <summary>
/// A glow in the skin's color around the edges of the screen that grows as health runs out (see
/// <see cref="SkinStyle.FailVignetteOpacity"/>), at its strongest when the player has died
/// </summary>
public partial class FailVignette : CanvasLayer
{
    private const string shader_code = """
        shader_type canvas_item;

        uniform vec4 tint = vec4(0.9, 0.05, 0.05, 1.0);
        uniform float strength = 0.0;
        uniform float aspect = 1.7778;

        void fragment() {
            vec2 p = (UV - 0.5) * vec2(aspect, 1.0);
            float edge = smoothstep(0.3, 0.5 * length(vec2(aspect, 1.0)), length(p));
            COLOR = vec4(tint.rgb, tint.a * edge * strength);
        }
        """;

    private static Shader shader;
    private readonly ColorRect rect;
    private readonly ShaderMaterial material;
    private Runner runner;
    private float opacity;
    private float shown = -1;

    public FailVignette()
    {
        Name = "FailVignette";
        Layer = 1;
        shader ??= new Shader { Code = shader_code };
        material = new ShaderMaterial { Shader = shader };
        rect = new ColorRect
        {
            Material = material,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorRight = 1,
            AnchorBottom = 1,
        };
        AddChild(rect);
    }

    /// <summary>
    /// True when the current skin has a fail vignette
    /// </summary>
    public static bool Wanted(SkinStyle style) => style.FailVignetteOpacity > 0;

    public void Setup(Runner runner)
    {
        this.runner = runner;
        SkinStyle style = SkinManager.Instance.Skin.Style;
        opacity = (float)Math.Clamp(style.FailVignetteOpacity, 0, 1);
        material.SetShaderParameter("tint", SkinStyle.ParseColor(style.FailVignetteColor) ?? new Color(0.9f, 0.05f, 0.05f));
        shown = -1;
        Visible = opacity > 0;
    }

    public override void _Process(double delta)
    {
        Attempt attempt = runner?.Attempt;

        if (!Visible || attempt == null)
        {
            return;
        }

        float lost = attempt.Alive ? 1 - (float)Math.Clamp(attempt.Health / 100, 0, 1) : 1;
        float strength = opacity * lost;

        if (Math.Abs(strength - shown) > 0.001f)
        {
            Vector2 size = GetViewport().GetVisibleRect().Size;
            material.SetShaderParameter("strength", strength);
            material.SetShaderParameter("aspect", size.Y > 0 ? size.X / size.Y : 16f / 9);
            shown = strength;
        }
    }
}
