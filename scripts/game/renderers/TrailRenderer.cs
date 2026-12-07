using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// this isn't actually a renderer
public partial class TrailRenderer : Node
{
    [Export]
    private MeshInstance3D cursor;

    [Export]
    private MultiMeshInstance3D cursorTrail;

    [Export]
    private Runner runner;

    private const float trail_spawn_rate = 240;
    private const float trail_min_detail = 0;
    private const float trail_max_detail = 100f;

    private List<CursorTrailData> activeTrailsData = [];
    private double deltaAccumulator;

    // Grid units per second between which the smart trail goes from hidden to fully shown
    private const float smart_trail_min_speed = 3;
    private const float smart_trail_max_speed = 14;
    private const double smart_trail_smoothing = 15;
    private Vector2 lastPosition;
    private float cursorSpeed;

    public override void _ExitTree()
    {
        // cleanup so meshes don't stay after the scene reloads
        activeTrailsData.Clear();
        cursorTrail.Multimesh.InstanceCount = 0;
    }

    public override void _Process(double delta)
    {
        if (!runner.Attempt.Settings.CursorTrail || !runner.Playing)
            return;
        updateCursorTrail(delta);
    }

    private void updateCursorTrail(double delta)
    {
        ulong now = Time.GetTicksUsec();

        if (delta > 0)
        {
            float speed = runner.Attempt.CursorPosition.DistanceTo(lastPosition) / (float)delta;
            cursorSpeed = Mathf.Lerp(cursorSpeed, speed, 1 - (float)Math.Exp(-smart_trail_smoothing * delta));
            lastPosition = runner.Attempt.CursorPosition;
        }

        processTrailSpawning(delta, now);
        cullExpiredTrails(now);
        updateTrailRendering(now);
    }

    private void processTrailSpawning(double delta, ulong now)
    {
        float trailDetail = (float)Mathf.Clamp(SettingsManager.Instance.Settings.TrailDetail.Value, trail_min_detail, trail_max_detail);
        float wantedEmission = trailDetail / trail_max_detail;

        float rate = wantedEmission * trail_spawn_rate;
        if (rate <= 0f)
            return;

        double interval = 1.0 / rate;
        deltaAccumulator += delta;

        int steps = (int)(deltaAccumulator / interval);
        if (steps <= 0)
            return;

        activeTrailsData.Add(new CursorTrailData(time: now, position: runner.Attempt.CursorPosition, rotation: cursor.Rotation.Z));
        deltaAccumulator -= interval * steps;
    }

    private void cullExpiredTrails(ulong now)
    {
        ulong maxLifeTime = (ulong)(SettingsManager.Instance.Settings.TrailTime.Value * 1_000_000);
        for (int i = activeTrailsData.Count - 1; i >= 0; i--)
        {
            CursorTrailData trail = activeTrailsData[i];
            ulong age = now - trail.Time;

            if (age >= maxLifeTime)
            {
                activeTrailsData.RemoveAt(i);
            }
        }
    }

    private void updateTrailRendering(ulong now)
    {
        float size = ((Vector2)cursor.Mesh.Get("size")).X;
        bool shrink = SkinManager.Instance.Skin.Style.TrailShrink;
        Color[] gradient = trailGradient();
        float visibility = SettingsManager.Instance.Settings.SmartTrail
            ? Math.Clamp((cursorSpeed - smart_trail_min_speed) / (smart_trail_max_speed - smart_trail_min_speed), 0, 1)
            : 1;
        cursorTrail.Multimesh.InstanceCount = activeTrailsData.Count;

        for (int j = 0; j < activeTrailsData.Count; j++)
        {
            CursorTrailData trail = activeTrailsData[j];

            Transform3D transform = Transform3D.Identity.Scaled(new Vector3(size, size, size)).Rotated(Vector3.Back, trail.Rotation);
            transform.Origin = new Vector3(trail.Position.X, trail.Position.Y, 0);

            // skip actually rendering the mesh if the player doesn't move the cursor
            bool skipRender = trail.Position.DistanceTo(runner.Attempt.CursorPosition) == 0;
            if (skipRender)
            {
                cursorTrail.Multimesh.SetInstanceTransform(j, transform);
                cursorTrail.Multimesh.SetInstanceColor(j, new Color(1, 1, 1, 0));
                continue;
            }

            // calculate trail's transparency
            //1. find total time that trail exists
            //2. find amount of steps till it fades
            //3. lerp from 1 (fully opaque) to 0 (fully transparent) with interpolated steps
            float elapsed = (now - trail.Time) / 1_000_000f;
            float step = (float)Math.Clamp(elapsed / SettingsManager.Instance.Settings.TrailTime.Value, 0f, 1f);
            float alpha = Mathf.Lerp(1, 0, step);

            // Some skins have the trail get smaller as it fades
            if (shrink)
            {
                transform.Basis = transform.Basis.Scaled(Vector3.One * (1 - step));
            }

            cursorTrail.Multimesh.SetInstanceTransform(j, transform);
            Color color = gradient.Length == 0 ? Colors.White : sampleGradient(gradient, step);
            color.A = alpha * visibility;
            cursorTrail.Multimesh.SetInstanceColor(j, color);
        }
    }

    private string[] gradientSource;
    private Color[] gradientColors = [];

    /// <summary>
    /// The skin's trail colors, parsed again only when the skin changes
    /// </summary>
    private Color[] trailGradient()
    {
        var source = SkinManager.Instance.Skin.Style.TrailGradient;

        if (gradientSource == null || !gradientSource.AsSpan().SequenceEqual(source.ToArray()))
        {
            gradientSource = [.. source];
            gradientColors = [.. source.Select(SkinStyle.ParseColor).Where(color => color != null).Select(color => color.Value)];
        }

        return gradientColors;
    }

    private static Color sampleGradient(Color[] colors, float position)
    {
        if (colors.Length == 1)
        {
            return colors[0];
        }

        float scaled = Math.Clamp(position, 0, 1) * (colors.Length - 1);
        int index = Math.Min((int)scaled, colors.Length - 2);

        return colors[index].Lerp(colors[index + 1], scaled - index);
    }
}
