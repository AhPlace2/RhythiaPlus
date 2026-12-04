using Godot;

namespace spaces;

public partial class Grid : BaseSpace
{
    // The look of the space as built, which a skin's grid settings scale
    private const float height = 10;
    private const float tiles = 34;
    private const float speed = 3;
    private const float fog_curve = 0.15f;

    private StandardMaterial3D tileMaterial;
    private float scrollSpeed = speed;

    public override void _Ready()
    {
        base._Ready();

        tileMaterial = (GetNode<MeshInstance3D>("Top").Mesh as PlaneMesh).Material as StandardMaterial3D;
    }

    public override void Load()
    {
        base.Load();

        ApplyStyle(SkinManager.Instance.Skin.Style);
    }

    /// <summary>
    /// Sizes the grid by the skin's settings: the gap between floor and ceiling, the cells, how fast the lines move and
    /// how soon they fade. A skin without grid settings keeps the space's own look.
    /// </summary>
    public void ApplyStyle(SkinStyle style)
    {
        tileMaterial ??= (GetNode<MeshInstance3D>("Top").Mesh as PlaneMesh).Material as StandardMaterial3D;
        float gap = (float)(style.GridCenterGap / SkinStyle.DEFAULT_GRID_CENTER_GAP);
        float cells = (float)(SkinStyle.DEFAULT_GRID_CELL_SIZE / style.GridCellSize);
        float falloff = (float)(SkinStyle.DEFAULT_GRID_FADE_FALLOFF / style.GridFadeFalloff);

        GetNode<Node3D>("Top").Position = Vector3.Up * Mathf.Clamp(height * gap, 2, 40);
        GetNode<Node3D>("Bottom").Position = Vector3.Down * Mathf.Clamp(height * gap, 2, 40);
        tileMaterial.Uv1Scale = Vector3.One * Mathf.Clamp(tiles * cells, 3, 300);
        scrollSpeed = speed * (float)(style.GridSpeed / SkinStyle.DEFAULT_GRID_SPEED);
        GetNode<WorldEnvironment>("WorldEnvironment").Environment.FogDepthCurve = Mathf.Clamp(fog_curve * falloff, 0.02f, 2);
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        tileMaterial.AlbedoColor = NoteHitColor;
        tileMaterial.Uv1Offset += Vector3.Up * (float)delta * scrollSpeed;
    }
}
