using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

/// <summary>
/// Optional help drawn with the notes: the combo number on each of the next ones, and a square that closes in on the
/// first note and the first one after a break
/// </summary>
public partial class NoteExtras : Node3D
{
    // More can't be told apart anyway
    private const int max_numbers = 24;
    private const double marker_seconds = 1;
    private const float marker_start = 2.5f;

    private readonly List<Label3D> numbers = [];
    private MeshInstance3D marker;
    private int shown;

    public override void _Ready()
    {
        marker = new()
        {
            Name = "FirstNoteMarker",
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = frame(0.5f, 0.45f),
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DisableFog = true,
            },
        };

        AddChild(marker);
    }

    /// <summary>
    /// Call before the notes of a frame
    /// </summary>
    public void Begin() => shown = 0;

    /// <summary>
    /// Call after the notes of a frame
    /// </summary>
    public void End()
    {
        for (int i = shown; i < numbers.Count; i++)
        {
            numbers[i].Visible = false;
        }
    }

    public void ShowNumber(Note note, uint combo, float opacity)
    {
        if (shown >= max_numbers)
        {
            return;
        }

        if (shown == numbers.Count)
        {
            Label3D created = new()
            {
                PixelSize = 0.005f,
                FontSize = 64,
                OutlineSize = 16,
                Shaded = false,
                DoubleSided = false,
                RenderPriority = 2,
                OutlineRenderPriority = 1,
            };
            AddChild(created);
            numbers.Add(created);
        }

        Label3D label = numbers[shown++];
        string text = combo.ToString(CultureInfo.InvariantCulture);

        // Setting the same text again would still draw it anew
        if (label.Text != text)
        {
            label.Text = text;
        }

        label.Visible = true;
        label.Position = note.Transform.Origin + new Vector3(0, 0, 0.02f);
        label.Scale = Vector3.One * (text.Length > 3 ? 0.75f : 1);
        label.Modulate = new(1, 1, 1, opacity);
        label.OutlineModulate = new(0, 0, 0, opacity);
    }

    /// <summary>
    /// Places the square for the next note of <paramref name="attempt"/>, if that note comes after a break
    /// </summary>
    public void UpdateMarker(Attempt attempt, Note next, Color color, float noteSize)
    {
        double wait = next == null ? -1 : (next.Millisecond - attempt.Progress) / attempt.Speed / 1000;
        bool first = next != null && (next.Index <= (int)attempt.FirstNote || isAfterBreak(attempt, next));

        marker.Visible = attempt.Settings.FirstNoteMarker && first && wait is >= 0 and <= marker_seconds;

        if (!marker.Visible)
        {
            return;
        }

        float left = (float)(wait / marker_seconds);

        marker.Position = new(next.X, next.Y, 0);
        marker.Scale = Vector3.One * noteSize * Mathf.Lerp(1.1f, marker_start, left);
        color.A = Math.Min(1, (1 - left) * 3);
        ((StandardMaterial3D)marker.MaterialOverride).AlbedoColor = color;
    }

    private static bool isAfterBreak(Attempt attempt, Note note) =>
        note.Millisecond - attempt.Map.Notes[note.Index - 1].Millisecond >= Constants.BREAK_TIME * attempt.Speed;

    /// <summary>
    /// A flat square outline
    /// </summary>
    private static ArrayMesh frame(float outer, float inner)
    {
        Vector3[] corners = new Vector3[8];
        int[] indices = new int[24];

        for (int i = 0; i < 4; i++)
        {
            Vector3 corner = new(i is 1 or 2 ? 1 : -1, i >= 2 ? 1 : -1, 0);
            corners[i] = corner * outer;
            corners[i + 4] = corner * inner;

            int next = (i + 1) % 4;
            int[] sides = [i, next, next + 4, i, next + 4, i + 4];
            sides.CopyTo(indices, i * 6);
        }

        Godot.Collections.Array arrays = [];
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = corners;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        ArrayMesh mesh = new();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        return mesh;
    }
}
