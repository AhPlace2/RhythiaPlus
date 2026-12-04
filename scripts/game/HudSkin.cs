using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Gives a HUD the skin's look: its font, text colors and sizes, hidden parts, combo and panel style, and its own
/// layout (see <see cref="SkinStyle.Layout"/>): parts in their own size and color, and parts taken out of the HUD and
/// put somewhere on the screen. Texts from the side panels are shown on the screen by a copy that follows the panel's
/// text; the bars, title and combo are moved in the 3D scene to where the camera shows them there. Used by the game's
/// HUD and by the copy of it in the settings preview.
/// </summary>
public sealed class HudSkin
{
    private readonly Node owner;
    private readonly Node root;
    private readonly Camera3D camera;
    private readonly Node3D panelLeft;
    private readonly Node3D panelRight;

    /// <summary>
    /// A skin look for the HUD under <paramref name="root"/>, seen by <paramref name="camera"/>. Screen texts go in a
    /// layer under <paramref name="owner"/>, which is in the viewport they show in.
    /// </summary>
    public HudSkin(Node owner, Node root, Camera3D camera, Node3D panelLeft, Node3D panelRight)
    {
        this.owner = owner;
        this.root = root;
        this.camera = camera;
        this.panelLeft = panelLeft;
        this.panelRight = panelRight;
    }

    /// <summary>
    /// Puts back the last skin's look and gives the HUD the current skin's
    /// </summary>
    public void Apply()
    {
        undoHudLayout();
        applyHudFont();
        applyHudStyle();
        applyHudLayout(SkinManager.Instance.Skin.Style);
    }

    /// <summary>
    /// Keeps the skin's look up to date as the HUD's texts change and the camera moves
    /// </summary>
    public void Update()
    {
        FitPanelLabels();
        UpdateLayout();
    }

    // The game's own HUD fonts and label looks, to put back when the next skin does not change them
    private readonly Dictionary<Label, Font> originalLabelFonts = [];
    private readonly Dictionary<Label, LabelSettings> originalLabelSettings = [];
    private readonly Dictionary<Label3D, Font> originalLabel3DFonts = [];
    private readonly Dictionary<Label3D, Color> originalLabel3DColors = [];
    private readonly Dictionary<Label3D, Color> originalLabel3DOutlines = [];
    private readonly Dictionary<CanvasItem, Color> originalItemColors = [];

    // HUD parts a skin hid that the game does not show again by itself
    private readonly List<Node3D> hiddenBySkin = [];

    /// <summary>
    /// Panel texts the skin made larger: the size it asks for, and the text that size was last fitted to
    /// </summary>
    private readonly Dictionary<Label, (int Size, string Text)> scaledPanelLabels = [];
    private readonly Dictionary<Label, Vector2> originalLabelSizes = [];

    // Panels before the skin moved and turned them, to put back when the game ends
    private Transform3D? panelLeftBeforeSkin;
    private Transform3D? panelRightBeforeSkin;

    // The combo number's own size and place, and the extra panel texts a skin can add
    private int comboFontSize = -1;
    private Vector3 comboPosition;
    private Label gradeLabel;
    private Label pausesLabel;

    /// <summary>
    /// Uses the skin's font for every text in the HUD, or the game's own fonts when the skin has none, and the skin's
    /// text color on the side panels
    /// </summary>
    private void applyHudFont()
    {
        FontFile font = SkinManager.Instance.Skin.HudFont;
        Color? textColor = SkinStyle.ParseColor(SkinManager.Instance.Skin.Style.TextColor);
        float textScale = (float)SkinManager.Instance.Skin.Style.TextScale;
        scaledPanelLabels.Clear();

        foreach (Node node in root.FindChildren("*", "", true, false))
        {
            if (node is Label label)
            {
                if (!originalLabelFonts.ContainsKey(label))
                {
                    originalLabelFonts[label] = label.GetThemeFont("font");
                    originalLabelSettings[label] = label.LabelSettings;
                    originalLabelSizes[label] = label.Size;
                }

                label.AddThemeFontOverride("font", font ?? originalLabelFonts[label]);

                // Label settings carry their own font, which wins over the theme's
                LabelSettings original = originalLabelSettings[label];
                bool panelText = label.GetParent() is SubViewport viewport && viewport.Name.ToString().StartsWith("Panel", StringComparison.Ordinal);
                Color? color = panelText ? textColor : null;
                float scale = panelText ? textScale : 1;

                if (original != null && (font != null || color != null || scale != 1))
                {
                    var labelSettings = (LabelSettings)original.Duplicate();
                    labelSettings.Font = font ?? original.Font;
                    labelSettings.FontSize = Math.Max(1, (int)Math.Round(original.FontSize * scale));

                    if (color is Color rgb)
                    {
                        labelSettings.FontColor = new Color(rgb, original.FontColor.A);
                    }

                    label.LabelSettings = labelSettings;

                    if (scale != 1)
                    {
                        scaledPanelLabels[label] = (labelSettings.FontSize, null);
                    }
                }
                else
                {
                    label.LabelSettings = original;

                    if (color is Color rgb)
                    {
                        label.AddThemeColorOverride("font_color", rgb);
                    }
                    else
                    {
                        label.RemoveThemeColorOverride("font_color");
                    }
                }
            }
            else if (node is Label3D label3D)
            {
                if (!originalLabel3DFonts.ContainsKey(label3D))
                {
                    originalLabel3DFonts[label3D] = label3D.Font;
                }

                label3D.Font = font ?? originalLabel3DFonts[label3D];
            }
        }
    }

    /// <summary>
    /// Shrinks panel texts that the skin made larger when they no longer fit their place, so long numbers are not
    /// cut off and do not run into each other
    /// </summary>
    public void FitPanelLabels()
    {
        foreach ((Label label, (int size, string text) fitted) in scaledPanelLabels.ToList())
        {
            if (!GodotObject.IsInstanceValid(label) || label.Text == fitted.text || label.LabelSettings == null)
            {
                continue;
            }

            // The place the text had before the skin made it larger, which grows with the text
            Font font = label.LabelSettings.Font ?? label.GetThemeFont("font");
            Vector2 room = originalLabelSizes.GetValueOrDefault(label, label.Size);

            if (label.GetParent() is SubViewport viewport)
            {
                room = new(Math.Min(room.X, viewport.Size.X), room.Y);
            }

            Vector2 needed = font.GetStringSize(label.Text, HorizontalAlignment.Left, -1, fitted.size);
            needed.Y = Math.Max(needed.Y, font.GetHeight(fitted.size));
            float fit = Math.Min(needed.X > room.X && room.X > 0 ? room.X / needed.X : 1, needed.Y > room.Y && room.Y > 0 ? room.Y / needed.Y : 1);

            // Never smaller than the game's own size
            int smallest = originalLabelSettings.GetValueOrDefault(label)?.FontSize ?? 1;
            label.LabelSettings.FontSize = Math.Max(Math.Min(smallest, fitted.size), (int)(fitted.size * fit));
            scaledPanelLabels[label] = (fitted.size, label.Text);
        }
    }

    /// <summary>
    /// Hides the HUD parts the skin turns off, and sets its combo color and panel opacity
    /// </summary>
    private void applyHudStyle()
    {
        SkinStyle style = SkinManager.Instance.Skin.Style;

        foreach (Node3D node in hiddenBySkin)
        {
            if (GodotObject.IsInstanceValid(node))
            {
                node.Visible = true;
            }
        }

        hiddenBySkin.Clear();

        foreach (string part in style.Hidden)
        {
            if (!SkinStyle.PARTS.TryGetValue(part, out string[] paths))
            {
                continue;
            }

            foreach (string path in paths)
            {
                Node node = root.GetNodeOrNull(path);

                if (node is Node3D node3D)
                {
                    node3D.Visible = false;
                    hiddenBySkin.Add(node3D);
                }
                else if (node is CanvasItem item)
                {
                    // Panel texts are shown again by their panel every game
                    item.Visible = false;
                }
            }
        }

        if (root.GetNodeOrNull("Combo/Label") is Label3D combo)
        {
            if (!originalLabel3DColors.ContainsKey(combo))
            {
                originalLabel3DColors[combo] = combo.Modulate;
                originalLabel3DOutlines[combo] = combo.OutlineModulate;
            }

            Color? comboColor = SkinStyle.ParseColor(style.ComboColor);
            combo.Modulate = comboColor ?? originalLabel3DColors[combo];

            // The combo's outline fades with it
            Color outline = originalLabel3DOutlines[combo];
            outline.A *= comboColor?.A ?? 1;
            combo.OutlineModulate = outline;
        }

        // The ring around the combo multiplier takes the skin's color and opacity
        if (root.GetNodeOrNull("PanelLeft/PanelLeftViewport/MultiplierProgress") is CanvasItem ring)
        {
            if (!originalItemColors.ContainsKey(ring))
            {
                originalItemColors[ring] = ring.Modulate;
            }

            ring.Modulate = SkinStyle.ParseColor(style.ComboRingColor) ?? originalItemColors[ring];
        }

        float panelTransparency = 1 - (float)Math.Clamp(style.PanelOpacity ?? 1, 0, 1);

        foreach (string panel in new[] { "PanelLeft", "PanelRight" })
        {
            // Set by name: the settings preview's panels are meshes whose scripts know them only as 3D nodes
            if (root.GetNodeOrNull(panel) is Node3D geometry && geometry.IsClass("GeometryInstance3D"))
            {
                geometry.Set("transparency", panelTransparency);
            }
        }

        applyPanelLayout(style);
        applyComboLayout(style);
        applyPanelExtras(style);
    }

    /// <summary>
    /// Moves the side panels apart by the skin's gap and turns them by its angle. The gap is in panel pixels, 100 to a
    /// unit; the angle is a fraction of a half turn, which puts the game's own angle of 10 degrees near 0.05.
    /// </summary>
    private void applyPanelLayout(SkinStyle style)
    {
        UndoPanelLayout();

        if (style.PanelGap == 0 && style.PanelAngle == null)
        {
            return;
        }

        panelLeftBeforeSkin = panelLeft.Transform;
        panelRightBeforeSkin = panelRight.Transform;

        float gap = (float)Math.Clamp(style.PanelGap, -200, 400) / 100;

        foreach ((Node3D panel, float side) in new[] { (panelLeft, -1f), (panelRight, 1f) })
        {
            Transform3D transform = panel.Transform;
            transform.Origin += new Vector3(side * gap, 0, 0);

            if (style.PanelAngle is double angle)
            {
                // Turned toward the playfield, the same way the game turns it, around the panel's own middle
                float turn = transform.Basis.GetEuler().Y;
                float direction = turn == 0 ? -side : Math.Sign(turn);
                transform.Basis = new Basis(Vector3.Up, direction * (float)Math.Clamp(angle * Math.PI, -Math.PI / 3, Math.PI / 3));
            }

            panel.Transform = transform;
        }
    }

    public void UndoPanelLayout()
    {
        if (panelLeftBeforeSkin is Transform3D left)
        {
            panelLeft.Transform = left;
        }

        if (panelRightBeforeSkin is Transform3D right)
        {
            panelRight.Transform = right;
        }

        panelLeftBeforeSkin = null;
        panelRightBeforeSkin = null;
    }

    /// <summary>
    /// Sizes the combo number on the playfield and places it at the skin's height, in percent of the playfield from its
    /// top edge
    /// </summary>
    private void applyComboLayout(SkinStyle style)
    {
        if (root.GetNodeOrNull("Combo/Label") is not Label3D combo)
        {
            return;
        }

        if (comboFontSize < 0)
        {
            comboFontSize = combo.FontSize;
            comboPosition = combo.Position;
        }

        combo.FontSize = Math.Max(1, (int)Math.Round(comboFontSize * style.ComboSize / 100));

        if (style.ComboPosition is double percent)
        {
            // The playfield seen at the label's depth: same size on screen as the grid at the camera's distance
            float depth = camera.Position.Z - comboPosition.Z;
            float half = (float)(Constants.GRID_SIZE / 2) * depth / Math.Max(0.01f, camera.Position.Z);
            combo.Position = new Vector3(comboPosition.X, half - (float)Math.Clamp(percent, -50, 150) / 100 * 2 * half, comboPosition.Z);
        }
        else
        {
            combo.Position = comboPosition;
        }
    }

    /// <summary>
    /// Adds the grade and pause count to the left panel when the skin wants them
    /// </summary>
    private void applyPanelExtras(SkinStyle style)
    {
        var viewport = root.GetNodeOrNull<SubViewport>("PanelLeft/PanelLeftViewport");

        if (viewport == null)
        {
            return;
        }

        Label score = viewport.GetNode<Label>("Score");
        gradeLabel ??= panelLabel(viewport, score, "Grade", 0.13f, 1);
        pausesLabel ??= panelLabel(viewport, score, "Pauses", 0.95f, 0.5f);

        var settings = SettingsManager.Instance.Settings;
        bool panelShown = !settings.SimpleHUD && !settings.SuperSimpleHUD;
        gradeLabel.Visible = style.ShowGrade && panelShown;
        pausesLabel.Visible = style.ShowPauses && panelShown;
        gradeLabel.LabelSettings = score.LabelSettings;
        pausesLabel.LabelSettings = (LabelSettings)score.LabelSettings.Duplicate();
        pausesLabel.LabelSettings.FontSize = Math.Max(1, score.LabelSettings.FontSize / 2);
    }

    private static Label panelLabel(SubViewport viewport, Label template, string name, float height, float scale)
    {
        var label = new Label
        {
            Name = name,
            AnchorLeft = 0,
            AnchorRight = 1,
            AnchorTop = height,
            AnchorBottom = height,
            OffsetTop = -40 * scale,
            OffsetBottom = 40 * scale,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
            Theme = template.Theme,
        };

        viewport.AddChild(label);

        return label;
    }

    /// <summary>
    /// Shows the grade and pause count on the left panel, when the skin added them
    /// </summary>
    public void UpdatePanelExtras(string grade, int pauses)
    {
        if (gradeLabel?.Visible == true)
        {
            gradeLabel.Text = grade;
        }

        if (pausesLabel?.Visible == true)
        {
            pausesLabel.Text = string.Format(util.I18n.LocaleCulture, util.I18n.Tr("{0} pauses"), pauses);
        }
    }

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
    private sealed record PlacedText(HudElement Element, Label Source, Label Copy, Node3D Panel, SubViewport Viewport, int Size);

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
            if (GodotObject.IsInstanceValid(node))
            {
                node.Transform = transform;
            }
        }

        foreach ((Label3D label, Color color) in layoutLabel3DColors)
        {
            if (GodotObject.IsInstanceValid(label))
            {
                label.Modulate = color;
            }
        }

        foreach ((Control control, var original) in layoutControls)
        {
            if (GodotObject.IsInstanceValid(control))
            {
                control.Scale = original.Scale;
                control.PivotOffset = original.Pivot;
                control.Modulate = original.Modulate;
                control.SelfModulate = original.SelfModulate;
            }
        }

        foreach (PlacedText text in placedTexts)
        {
            if (GodotObject.IsInstanceValid(text.Copy))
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
        int numberSize = root.GetNodeOrNull<Label>("PanelRight/PanelRightViewport/Accuracy")?.LabelSettings?.FontSize ?? 0;

        foreach (HudElement element in style.Layout)
        {
            if (element.Part == null || !HudElement.PARTS.TryGetValue(element.Part, out string[] paths))
            {
                continue;
            }

            Node[] nodes = [.. paths.Select(path => root.GetNodeOrNull(path)).Where(node => node != null)];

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
                    float depth = -(camera.GlobalTransform.AffineInverse() * anchor).Z;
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
                && viewport.GetParent() is Node3D panel
            )
            {
                layoutLayer ??= addLayoutLayer();

                var copy = new Label
                {
                    Name = element.Part,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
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

        UpdateLayout();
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
        owner.AddChild(layer);

        return layer;
    }

    /// <summary>
    /// Keeps the parts the skin put on the screen at their places while the camera moves, and the copies of panel texts
    /// showing what their panel shows
    /// </summary>
    public void UpdateLayout()
    {
        if (placedNodes.Count == 0 && placedTexts.Count == 0)
        {
            return;
        }

        Vector2 screen = owner.GetViewport().GetVisibleRect().Size;

        foreach (PlacedNodes placed in placedNodes)
        {
            Vector2 point = new((float)placed.Element.X * screen.X, (float)placed.Element.Y * screen.Y);
            Vector3 target = camera.ProjectPosition(point, placed.Depth);

            for (int i = 0; i < placed.Nodes.Length; i++)
            {
                if (GodotObject.IsInstanceValid(placed.Nodes[i]))
                {
                    placed.Nodes[i].GlobalPosition = target + placed.Offsets[i];
                }
            }
        }

        foreach (PlacedText placed in placedTexts)
        {
            if (!GodotObject.IsInstanceValid(placed.Source) || !GodotObject.IsInstanceValid(placed.Copy))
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
    private float panelPixels(Node3D panel, SubViewport viewport)
    {
        if (panel.Get("mesh").Obj is not QuadMesh quad || viewport.Size.Y <= 0)
        {
            return 1;
        }

        Vector3 top = panel.GlobalTransform * new Vector3(0, quad.Size.Y / 2, 0);
        Vector3 bottom = panel.GlobalTransform * new Vector3(0, -quad.Size.Y / 2, 0);

        if (camera.IsPositionBehind(top) || camera.IsPositionBehind(bottom))
        {
            return 1;
        }

        return camera.UnprojectPosition(top).DistanceTo(camera.UnprojectPosition(bottom)) / viewport.Size.Y;
    }
}
