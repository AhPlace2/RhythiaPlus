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

    /// <summary>
    /// Colors the cursor trail fades through, from new to old, as #rrggbb; empty for the trail image's own colors
    /// </summary>
    public List<string> TrailGradient { get; set; } = [];

    /// <summary>
    /// What a hit note leaves: "splash" (a ring), "break" (pieces), or null for nothing
    /// </summary>
    public string HitEffect { get; set; }

    /// <summary>
    /// Color of the hit effect as #rrggbb; null uses the note's color
    /// </summary>
    public string HitEffectColor { get; set; }

    public double SplashRadius { get; set; } = 1;
    public double SplashThickness { get; set; } = 0.1;
    public double SplashOpacity { get; set; } = 1;
    public double BreakSpeed { get; set; } = 1;
    public double BreakStartOpacity { get; set; } = 1;
    public double BreakFallSpeed { get; set; } = 1;
    public int BreakPieces { get; set; } = 2;
    public double BreakRandomness { get; set; }

    /// <summary>
    /// Arrow shapes that move out from the playfield, drawn over the background
    /// </summary>
    public bool Chevrons { get; set; }
    public double ChevronOpacity { get; set; } = 0.25;
    public double ChevronWidth { get; set; } = 12;
    public double ChevronGap { get; set; } = 1250;
    public double ChevronSpeed { get; set; } = 0.7;
    public double ChevronSmallSize { get; set; } = 430;
    public double ChevronLargeSize { get; set; } = 435;

    /// <summary>
    /// Light rays that turn slowly around the playfield, drawn over the background
    /// </summary>
    public bool Rays { get; set; }
    public double RaysIntensity { get; set; } = 0.4;
    public double RaysOpacity { get; set; } = 0.2;
    public double RaysWidth { get; set; } = 12;

    /// <summary>
    /// Color of the chevrons and rays as #rrggbb, and whether they take the color of the last hit note instead
    /// </summary>
    public string AccentColor { get; set; }
    public bool AccentFromHitNote { get; set; }

    /// <summary>
    /// Extra space between the playfield and the side panels, in panel pixels
    /// </summary>
    public double PanelGap { get; set; }

    /// <summary>
    /// How far the side panels turn toward the player, as a fraction of a half turn; null keeps the game's angle
    /// </summary>
    public double? PanelAngle { get; set; }

    /// <summary>
    /// Size of the numbers on the side panels, 1 for the game's size
    /// </summary>
    public double TextScale { get; set; } = 1;

    /// <summary>
    /// Size of the combo number on the playfield, 100 for the game's size, and its height from the top of the
    /// playfield in percent; null keeps the game's place
    /// </summary>
    public double ComboSize { get; set; } = 100;
    public double? ComboPosition { get; set; }

    /// <summary>
    /// Extra panel texts: the grade for the current accuracy and how often the game was paused
    /// </summary>
    public bool ShowGrade { get; set; }
    public bool ShowPauses { get; set; }

    public bool IsEmpty =>
        Hidden.Count == 0
        && TextColor == null
        && ComboColor == null
        && PanelOpacity == null
        && !TrailShrink
        && TrailGradient.Count == 0
        && HitEffect == null
        && !Chevrons
        && !Rays
        && PanelGap == 0
        && PanelAngle == null
        && TextScale == 1
        && ComboSize == 100
        && ComboPosition == null
        && !ShowGrade
        && !ShowPauses;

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
