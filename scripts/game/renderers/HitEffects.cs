using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// What a skin shows where a note is hit (see <see cref="SkinStyle.HitEffect"/>): a ring that grows and fades
/// ("splash"), or the note breaking into pieces that fly apart and fall ("break"). Sits with the notes, so it uses
/// their positions.
/// </summary>
public partial class HitEffects : Node3D
{
    private const int max_effects = 128;
    private const double splash_seconds = 0.35;
    private const double break_seconds = 0.6;

    private const string ring_shader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled;

        varying float thickness;

        void vertex() {
            thickness = INSTANCE_CUSTOM.x;
        }

        void fragment() {
            float distance = length(UV * 2.0 - 1.0);
            float inner = 1.0 - thickness;
            float ring = smoothstep(inner - 0.04, inner, distance) * (1.0 - smoothstep(0.96, 1.0, distance));
            ALBEDO = COLOR.rgb;
            ALPHA = COLOR.a * ring;
        }
        """;

    private readonly struct Effect(double start, Vector2 position, Color color, float[] angles)
    {
        public readonly double Start = start;
        public readonly Vector2 Position = position;
        public readonly Color Color = color;
        public readonly float[] Angles = angles;
    }

    private readonly List<Effect> effects = [];
    private readonly Random random = new();
    private MultiMeshInstance3D rings;
    private MultiMeshInstance3D pieces;
    private Runner runner;
    private SkinStyle style;
    private float noteSize = 0.875f;

    public override void _Ready()
    {
        rings = new()
        {
            Name = "Rings",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new()
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = new QuadMesh { Size = Vector2.One },
            },
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = ring_shader } },
        };

        pieces = new()
        {
            Name = "Pieces",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new() { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true },
        };

        AddChild(rings);
        AddChild(pieces);
    }

    /// <summary>
    /// Starts showing the current skin's hit effect for the game <paramref name="runner"/> plays, or with no runner
    /// for the hits passed to <see cref="Spawn"/>
    /// </summary>
    public void Setup(Runner runner, SettingsProfile settings)
    {
        this.runner?.HitResultChanged -= onHit;

        this.runner = runner;
        style = SkinManager.Instance.Skin.Style;
        noteSize = (float)settings.NoteSize.Value;
        effects.Clear();
        rings.Multimesh.InstanceCount = 0;
        pieces.Multimesh.InstanceCount = 0;
        pieces.Multimesh.Mesh = SkinManager.Instance.Skin.NoteMesh;

        if (style.HitEffect != null && runner != null)
        {
            runner.HitResultChanged += onHit;
        }
    }

    public override void _ExitTree()
    {
        runner?.HitResultChanged -= onHit;
        runner = null;
    }

    private void onHit(int noteIndex, HitResult result)
    {
        if (result != HitResult.Hit || runner?.Attempt == null)
        {
            return;
        }

        Note note = runner.Attempt.Map.Notes[noteIndex];
        Color[] colors = SkinManager.Instance.Skin.NoteColors;
        Spawn(new(note.X, note.Y), colors.Length > 0 ? colors[note.Index % colors.Length] : Colors.White);
    }

    /// <summary>
    /// Shows the skin's hit effect for a note of <paramref name="noteColor"/> hit at <paramref name="position"/>, in
    /// grid units
    /// </summary>
    public void Spawn(Vector2 position, Color noteColor)
    {
        if (style?.HitEffect == null || effects.Count >= max_effects)
        {
            return;
        }

        Color? effectColor = SkinStyle.ParseColor(style.HitEffectColor);
        float[] angles = [];

        if (style.HitEffect == "break")
        {
            // The pieces take the note's color, tinted by the effect color
            noteColor *= effectColor ?? Colors.White;
            angles = new float[Math.Clamp(style.BreakPieces, 1, 16)];
            float randomness = (float)Math.Clamp(style.BreakRandomness, 0, 1);

            for (int i = 0; i < angles.Length; i++)
            {
                angles[i] = Mathf.Tau * (i + 0.25f) / angles.Length + (float)(random.NextDouble() - 0.5) * Mathf.Tau * randomness;
            }
        }
        else
        {
            noteColor = effectColor ?? noteColor;
        }

        effects.Add(new(Time.GetTicksUsec() / 1e6, position, noteColor, angles));
    }

    public override void _Process(double delta)
    {
        if (style?.HitEffect == null)
        {
            return;
        }

        double now = Time.GetTicksUsec() / 1e6;
        bool splash = style.HitEffect == "splash";
        double length = splash ? splash_seconds : break_seconds / Math.Max(0.1, style.BreakSpeed);

        effects.RemoveAll(effect => now - effect.Start >= length);

        if (splash)
        {
            drawRings(now);
        }
        else
        {
            drawPieces(now, length);
        }
    }

    private void drawRings(double now)
    {
        MultiMesh multimesh = rings.Multimesh;
        multimesh.InstanceCount = effects.Count;

        float thickness = (float)Math.Clamp(style.SplashThickness, 0.01, 1);
        float opacity = (float)Math.Clamp(style.SplashOpacity, 0, 1);
        float radius = (float)Math.Max(0, style.SplashRadius);

        for (int i = 0; i < effects.Count; i++)
        {
            Effect effect = effects[i];
            float t = (float)((now - effect.Start) / splash_seconds);
            float eased = 1 - (1 - t) * (1 - t);

            // Starts at the note's size and grows by the radius, measured in note sizes
            float size = noteSize * (1 + radius * eased);
            Color color = effect.Color;
            color.A = opacity * (1 - t);

            multimesh.SetInstanceTransform(
                i,
                new Transform3D(Basis.Identity.Scaled(new Vector3(size, size, 1)), new Vector3(effect.Position.X, effect.Position.Y, 0))
            );
            multimesh.SetInstanceColor(i, color);
            multimesh.SetInstanceCustomData(i, new Color(thickness, 0, 0, 0));
        }
    }

    private void drawPieces(double now, double length)
    {
        MultiMesh multimesh = pieces.Multimesh;
        int count = 0;

        foreach (Effect effect in effects)
        {
            count += effect.Angles.Length;
        }

        multimesh.InstanceCount = count;

        float speed = 1.6f * (float)Math.Max(0.1, style.BreakSpeed);
        float gravity = 6f * (float)Math.Max(0, style.BreakFallSpeed);
        float startOpacity = (float)Math.Clamp(style.BreakStartOpacity, 0, 1);
        int index = 0;

        foreach (Effect effect in effects)
        {
            float seconds = (float)(now - effect.Start);
            float t = (float)(seconds / length);
            float scale = noteSize / 2 / Mathf.Sqrt(effect.Angles.Length);
            Color color = effect.Color;
            color.A = startOpacity * (1 - t);

            foreach (float angle in effect.Angles)
            {
                Vector2 direction = Vector2.FromAngle(angle);
                Vector3 position = new(
                    effect.Position.X + direction.X * speed * seconds,
                    effect.Position.Y + direction.Y * speed * seconds - gravity * seconds * seconds / 2,
                    0
                );
                Basis basis = Basis.Identity.Rotated(Vector3.Back, angle + seconds * 6).Scaled(Vector3.One * scale);

                multimesh.SetInstanceTransform(index, new Transform3D(basis, position));
                multimesh.SetInstanceColor(index, color);
                index++;
            }
        }
    }
}
