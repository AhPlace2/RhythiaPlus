using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// The skin's own HUD layout (see <see cref="SkinStyle.Layout"/>): parts in their own size and color, and parts taken
/// out of the HUD and put somewhere on the screen. Texts from the side panels are shown on the screen by a copy that
/// follows the panel's text; the bars, title and combo are moved in the 3D scene to where the camera shows them there.
/// </summary>
public partial class Runner
{
    /// <summary>
    /// A part of the HUD the skin put on the screen, with the nodes that move with it and how far from the first node
    /// each one is
    /// </summary>
    private sealed record PlacedNodes(HudElement Element, Node3D[] Nodes, Vector3[] Offsets, float Depth);

    /// <summary>
    /// A side panel text the skin put on the screen, and the copy that shows it there. Small panel numbers get the size
    /// of the panel's large ones there (<paramref name="Size"/>, 0 to keep their own), like every number on the side
    /// panels of the pack's game.
    /// </summary>
    private sealed record PlacedText(HudElement Element, Label Source, Label Copy, MeshInstance3D Panel, SubViewport Viewport, int Size);

    private readonly Dictionary<Node3D, Transform3D> layoutTransforms = [];
    private readonly Dictionary<Label3D, Color> layoutLabel3DColors = [];
    private readonly Dictionary<Control, (Vector2 Scale, Vector2 Pivot, Color Modulate, Color SelfModulate)> layoutControls = [];
    private readonly List<PlacedNodes> placedNodes = [];
    private readonly List<PlacedText> placedTexts = [];
    private CanvasLayer layoutLayer;

    /// <summary>
    /// Puts back what the last skin's layout changed, before this game's skin is applied
    /// </summary>
    private void undoHudLayout()
    {
        foreach ((Node3D node, Transform3D transform) in layoutTransforms)
        {
            if (IsInstanceValid(node))
            {
                node.Transform = transform;
            }
        }

        foreach ((Label3D label, Color color) in layoutLabel3DColors)
        {
            if (IsInstanceValid(label))
            {
                label.Modulate = color;
            }
        }

        foreach ((Control control, var original) in layoutControls)
        {
            if (IsInstanceValid(control))
            {
                control.Scale = original.Scale;
                control.PivotOffset = original.Pivot;
                control.Modulate = original.Modulate;
                control.SelfModulate = original.SelfModulate;
            }
        }

        foreach (PlacedText text in placedTexts)
        {
            if (IsInstanceValid(text.Copy))
            {
                text.Copy.QueueFree();
            }
        }

        layoutTransforms.Clear();
        layoutLabel3DColors.Clear();
        layoutControls.Clear();
        placedNodes.Clear();
        placedTexts.Clear();
    }

    /// <summary>
    /// Gives the HUD parts the skin's sizes, colors and places. Runs after the skin's fonts and HUD style, which set
    /// the texts and the combo's place this layout starts from.
    /// </summary>
    private void applyHudLayout(SkinStyle style)
    {
        int numberSize = HudManager.GetNodeOrNull<Label>("PanelRight/PanelRightViewport/Accuracy")?.LabelSettings?.FontSize ?? 0;

        foreach (HudElement element in style.Layout)
        {
            if (element.Part == null || !HudElement.PARTS.TryGetValue(element.Part, out string[] paths))
            {
                continue;
            }

            Node[] nodes = [.. paths.Select(path => HudManager.GetNodeOrNull(path)).Where(node => node != null)];

            if (nodes.Length == 0)
            {
                continue;
            }

            Color? color = SkinStyle.ParseColor(element.Color);
            float scale = (float)element.Scale;

            if (nodes[0] is Node3D)
            {
                Node3D[] nodes3D = [.. nodes.OfType<Node3D>()];

                foreach (Node3D node in nodes3D)
                {
                    layoutTransforms.TryAdd(node, node.Transform);
                }

                if (color is Color tint)
                {
                    foreach (Label3D label in nodes3D.OfType<Label3D>())
                    {
                        layoutLabel3DColors.TryAdd(label, label.Modulate);
                        label.Modulate = tint;
                    }
                }

                // The nodes after the first keep their place next to it, at the new size
                Vector3 anchor = nodes3D[0].GlobalPosition;
                Vector3[] offsets = [.. nodes3D.Select(node => (node.GlobalPosition - anchor) * scale)];

                for (int i = 0; i < nodes3D.Length; i++)
                {
                    nodes3D[i].Scale *= scale;
                    nodes3D[i].GlobalPosition = anchor + offsets[i];
                }

                if (element.X != null && element.Y != null)
                {
                    float depth = -(Camera.GlobalTransform.AffineInverse() * anchor).Z;
                    placedNodes.Add(new(element, nodes3D, offsets, Math.Max(0.1f, depth)));
                }

                continue;
            }

            Control[] controls = [.. nodes.OfType<Control>()];

            foreach (Control control in controls)
            {
                layoutControls.TryAdd(control, (control.Scale, control.PivotOffset, control.Modulate, control.SelfModulate));
            }

            // Every part grows around the middle of its first node
            Vector2 middle = controls[0].Position + controls[0].Size / 2;

            // Texts in a part led by a text grow by their font, the rest by their size
            bool byFont = controls[0] is Label;

            foreach (Control control in controls)
            {
                if (control is Label label)
                {
                    restyleLabel(label, color, byFont ? scale : 1);

                    if (byFont)
                    {
                        continue;
                    }
                }
                else if (color is Color tint)
                {
                    control.Modulate = tint;
                }

                control.PivotOffset = byFont ? control.Size / 2 : middle - control.Position;
                control.Scale *= scale;
            }

            if (
                element.X != null
                && element.Y != null
                && controls[0] is Label source
                && source.GetParent() is SubViewport viewport
                && viewport.GetParent() is MeshInstance3D panel
            )
            {
                layoutLayer ??= addLayoutLayer();

                var copy = new Label
                {
                    Name = element.Part,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                };

                layoutLayer.AddChild(copy);
                int size = element.Part is "Misses" or "Notes" ? (int)Math.Round(numberSize * element.Scale) : 0;
                placedTexts.Add(new(element, source, copy, panel, viewport, size));

                // The panel keeps the text's place but no longer shows it, nor the icons next to it
                foreach (Control control in controls)
                {
                    control.SelfModulate = Colors.Transparent;
                }
            }
        }

        updateHudLayout();
    }

    /// <summary>
    /// A label in the skin's color, and larger or smaller
    /// </summary>
    private void restyleLabel(Label label, Color? color, float scale)
    {
        if (label.LabelSettings != null)
        {
            var labelSettings = (LabelSettings)label.LabelSettings.Duplicate();

            if (color is Color tint)
            {
                labelSettings.FontColor = tint;
            }

            labelSettings.FontSize = Math.Max(1, (int)Math.Round(labelSettings.FontSize * scale));
            label.LabelSettings = labelSettings;

            if (scale > 1)
            {
                scaledPanelLabels[label] = (labelSettings.FontSize, null);
            }
        }
        else
        {
            if (color is Color tint)
            {
                label.AddThemeColorOverride("font_color", tint);
            }

            if (scale != 1)
            {
                label.AddThemeFontSizeOverride("font_size", Math.Max(1, (int)Math.Round(label.GetThemeFontSize("font_size") * scale)));
            }
        }
    }

    private CanvasLayer addLayoutLayer()
    {
        var layer = new CanvasLayer { Name = "HudLayout", Layer = 0 };
        AddChild(layer);

        return layer;
    }

    /// <summary>
    /// Keeps the parts the skin put on the screen at their places while the camera moves, and the copies of panel texts
    /// showing what their panel shows
    /// </summary>
    private void updateHudLayout()
    {
        if (placedNodes.Count == 0 && placedTexts.Count == 0)
        {
            return;
        }

        Vector2 screen = GetViewport().GetVisibleRect().Size;

        foreach (PlacedNodes placed in placedNodes)
        {
            Vector2 point = new((float)placed.Element.X * screen.X, (float)placed.Element.Y * screen.Y);
            Vector3 target = Camera.ProjectPosition(point, placed.Depth);

            for (int i = 0; i < placed.Nodes.Length; i++)
            {
                if (IsInstanceValid(placed.Nodes[i]))
                {
                    placed.Nodes[i].GlobalPosition = target + placed.Offsets[i];
                }
            }
        }

        foreach (PlacedText placed in placedTexts)
        {
            if (!IsInstanceValid(placed.Source) || !IsInstanceValid(placed.Copy))
            {
                continue;
            }

            bool shown = placed.Source.Visible && placed.Panel.IsVisibleInTree();
            placed.Copy.Visible = shown;

            if (!shown)
            {
                continue;
            }

            // The panel's pixels on the screen: the panel's height there over its picture's height
            float pixels = panelPixels(placed.Panel, placed.Viewport);

            placed.Copy.Text = placed.Source.Text;
            placed.Copy.AddThemeFontOverride("font", placed.Source.GetThemeFont("font"));

            if (placed.Source.LabelSettings is LabelSettings source)
            {
                int size = Math.Max(1, (int)Math.Round(Math.Max(source.FontSize, placed.Size) * pixels));

                if (
                    placed.Copy.LabelSettings?.FontSize != size
                    || placed.Copy.LabelSettings.FontColor != source.FontColor
                    || placed.Copy.LabelSettings.Font != source.Font
                )
                {
                    var settings = (LabelSettings)source.Duplicate();
                    settings.FontSize = size;
                    settings.OutlineSize = Math.Max(0, (int)Math.Round(source.OutlineSize * pixels));
                    placed.Copy.LabelSettings = settings;
                }
            }
            else
            {
                placed.Copy.LabelSettings = null;
                placed.Copy.AddThemeFontSizeOverride("font_size", Math.Max(1, (int)Math.Round(placed.Source.GetThemeFontSize("font_size") * pixels)));
                placed.Copy.AddThemeColorOverride("font_color", placed.Source.GetThemeColor("font_color"));
            }

            placed.Copy.Modulate = placed.Source.Modulate;
            placed.Copy.ResetSize();
            Vector2 middle = new((float)placed.Element.X * screen.X, (float)placed.Element.Y * screen.Y);
            placed.Copy.Position = middle - placed.Copy.Size / 2;
        }
    }

    /// <summary>
    /// Screen pixels to one pixel of a side panel's picture, from where the camera shows the panel
    /// </summary>
    private float panelPixels(MeshInstance3D panel, SubViewport viewport)
    {
        if (panel.Mesh is not QuadMesh quad || viewport.Size.Y <= 0)
        {
            return 1;
        }

        Vector3 top = panel.GlobalTransform * new Vector3(0, quad.Size.Y / 2, 0);
        Vector3 bottom = panel.GlobalTransform * new Vector3(0, -quad.Size.Y / 2, 0);

        if (Camera.IsPositionBehind(top) || Camera.IsPositionBehind(bottom))
        {
            return 1;
        }

        return Camera.UnprojectPosition(top).DistanceTo(Camera.UnprojectPosition(bottom)) / viewport.Size.Y;
    }
}
