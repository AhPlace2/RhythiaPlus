using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;

/// <summary>
/// How a skin changes the in-game HUD beyond its images: parts to hide, text and combo colors, panel opacity and the
/// cursor trail's shrinking. Skin packs (.rhs) set these; a skin without the file keeps the game's own look.
/// </summary>
public sealed class SkinStyle
{
    /// <summary>
    /// HUD parts that can be hidden, by name, and their nodes under the HUD. Parts that are 3D nodes are shown again
    /// by the game for a skin that does not hide them; panel texts are reset by their panel every game.
    /// </summary>
    public static readonly Dictionary<string, string[]> PARTS = new()
    {
        ["Health"] = ["Health"],
        ["ProgressBar"] = ["ProgressBar"],
        ["Time"] = ["Progress"],
        ["Title"] = ["Title"],
        ["Combo"] = ["Combo"],
        ["PanelLeft"] = ["PanelLeft"],
        ["PanelRight"] = ["PanelRight"],
        ["Score"] = ["PanelLeft/PanelLeftViewport/Score"],
        ["ComboRing"] = ["PanelLeft/PanelLeftViewport/MultiplierProgress", "PanelLeft/PanelLeftViewport/Multiplier"],
        ["Accuracy"] = ["PanelRight/PanelRightViewport/Accuracy"],
        ["Hits"] = ["PanelRight/PanelRightViewport/Hits", "PanelRight/PanelRightViewport/HitsIcon"],
        ["Misses"] = ["PanelRight/PanelRightViewport/Misses", "PanelRight/PanelRightViewport/MissesIcon"],
        ["Notes"] = ["PanelRight/PanelRightViewport/Sum", "PanelRight/PanelRightViewport/Line"],
    };

    private static readonly JsonSerializerOptions json_options = new() { WriteIndented = true };

    public List<string> Hidden { get; set; } = [];

    /// <summary>
    /// Color of the texts on the side panels, as #rrggbb
    /// </summary>
    public string TextColor { get; set; }

    /// <summary>
    /// Color and opacity of the combo number on the playfield, as #rrggbbaa
    /// </summary>
    public string ComboColor { get; set; }

    /// <summary>
    /// Opacity of the side panels, 0 to 1
    /// </summary>
    public double? PanelOpacity { get; set; }

    /// <summary>
    /// Cursor trail pieces get smaller as they fade
    /// </summary>
    public bool TrailShrink { get; set; }

    public bool IsEmpty => Hidden.Count == 0 && TextColor == null && ComboColor == null && PanelOpacity == null && !TrailShrink;

    public static Color? ParseColor(string html) => html != null && Color.HtmlIsValid(html) ? Color.FromHtml(html) : null;

    public static SkinStyle Load(string path)
    {
        if (!File.Exists(path))
        {
            return new();
        }

        try
        {
            return JsonSerializer.Deserialize<SkinStyle>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            Logger.Error(exception);
            return new();
        }
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, json_options));
}
