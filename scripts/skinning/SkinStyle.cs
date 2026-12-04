using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    /// Color of the ring around the combo multiplier on the left panel, as #rrggbbaa
    /// </summary>
    public string ComboRingColor { get; set; }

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
    /// The pack's background, as pictures (and at most one video) laid over each other, the first at the bottom.
    /// Empty when the skin has none, or only the plain background picture of older skins.
    /// </summary>
    public List<BackgroundLayer> Backgrounds { get; set; } = [];

    /// <summary>
    /// Color filling the screen under the background pictures, as #rrggbb, or null; and how strongly the space's
    /// moving scenery (tunnel, grid or waves) shows over it, 0 for not at all
    /// </summary>
    public string BackgroundColor { get; set; }
    public double SpaceOpacity { get; set; }

    /// <summary>
    /// The pack's grid, in its own units: size of a cell, gap between floor and ceiling, how fast the lines move and
    /// how quickly they fade into the distance. The defaults are the usual pack values and give the grid space's own
    /// look.
    /// </summary>
    public double GridCellSize { get; set; } = DEFAULT_GRID_CELL_SIZE;
    public double GridCenterGap { get; set; } = DEFAULT_GRID_CENTER_GAP;
    public double GridSpeed { get; set; } = DEFAULT_GRID_SPEED;
    public double GridFadeFalloff { get; set; } = DEFAULT_GRID_FADE_FALLOFF;

    public const double DEFAULT_GRID_CELL_SIZE = 320;
    public const double DEFAULT_GRID_CENTER_GAP = 1100;
    public const double DEFAULT_GRID_SPEED = 0.75;
    public const double DEFAULT_GRID_FADE_FALLOFF = 1.35;

    /// <summary>
    /// Color, as #rrggbb, and strongest opacity of the glow around the screen's edges as health runs out; 0 for none
    /// </summary>
    public string FailVignetteColor { get; set; }
    public double FailVignetteOpacity { get; set; }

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

    /// <summary>
    /// HUD parts the skin gives their own size, color or place on the screen (see <see cref="HudElement"/>)
    /// </summary>
    public List<HudElement> Layout { get; set; } = [];

    public bool IsEmpty =>
        Hidden.Count == 0
        && TextColor == null
        && ComboColor == null
        && ComboRingColor == null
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
        && !ShowPauses
        && Backgrounds.Count == 0
        && BackgroundColor == null
        && FailVignetteOpacity == 0
        && GridCellSize == DEFAULT_GRID_CELL_SIZE
        && GridCenterGap == DEFAULT_GRID_CENTER_GAP
        && GridSpeed == DEFAULT_GRID_SPEED
        && GridFadeFalloff == DEFAULT_GRID_FADE_FALLOFF
        && Layout.Count == 0;

    public static Color? ParseColor(string html) => html != null && Color.HtmlIsValid(html) ? Color.FromHtml(html) : null;

    public static SkinStyle Load(string path)
    {
        if (!File.Exists(path))
        {
            return new();
        }

        try
        {
            return (JsonSerializer.Deserialize<SkinStyle>(File.ReadAllText(path)) ?? new()).withoutNulls();
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            Logger.Error(exception);
            return new();
        }
    }

    /// <summary>
    /// A hand-written file can have null for a list or for items in it, which the rest of the game does not expect
    /// </summary>
    private SkinStyle withoutNulls()
    {
        Hidden = Hidden?.Where(part => part != null).ToList() ?? [];
        TrailGradient = TrailGradient?.Where(color => color != null).ToList() ?? [];
        Backgrounds = Backgrounds?.Where(layer => layer != null).ToList() ?? [];
        Layout = Layout?.Where(element => element != null).ToList() ?? [];

        return this;
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, json_options));
}

/// <summary>
/// One picture of a skin's background (see <see cref="SkinStyle.Backgrounds"/>), placed on the screen like a sticker,
/// or in the game's space next to the playfield
/// </summary>
public sealed class BackgroundLayer
{
    /// <summary>
    /// The value of <see cref="File"/> for the skin's background video
    /// </summary>
    public const string VIDEO = "video";

    /// <summary>
    /// The picture, as a path in the skin's folder, or <see cref="VIDEO"/>
    /// </summary>
    public string File { get; set; }

    /// <summary>
    /// How the picture fills its box: "cover" (all of the box, cutting off what does not fit), "contain" (all of the
    /// picture) or "stretch" (the box's shape)
    /// </summary>
    public string Fit { get; set; } = "cover";

    /// <summary>
    /// Where the middle of the box is and how large it is, as parts of the screen's width and height; how far it is
    /// turned, in degrees clockwise; and whether the picture is mirrored
    /// </summary>
    public double CenterX { get; set; } = 0.5;
    public double CenterY { get; set; } = 0.5;
    public double Width { get; set; } = 1;
    public double Height { get; set; } = 1;
    public double Rotation { get; set; }
    public bool Flip { get; set; }

    /// <summary>
    /// Color the picture is multiplied by, as #rrggbb, and its opacity
    /// </summary>
    public string Tint { get; set; }
    public double Opacity { get; set; } = 1;

    /// <summary>
    /// True when the picture stands in the game's space instead of on the screen, at <see cref="SpaceX"/>,
    /// <see cref="SpaceY"/> in playfield units (a note is one unit) and <see cref="SpaceWidth"/> by
    /// <see cref="SpaceHeight"/> large
    /// </summary>
    public bool InSpace { get; set; }
    public double SpaceX { get; set; }
    public double SpaceY { get; set; }
    public double SpaceWidth { get; set; } = 1;
    public double SpaceHeight { get; set; } = 1;
}

/// <summary>
/// One HUD part as the skin wants it: larger or smaller, in its own color, or taken out of its panel and put somewhere
/// on the screen
/// </summary>
public sealed class HudElement
{
    /// <summary>
    /// Which part, one of <see cref="PARTS"/>
    /// </summary>
    public string Part { get; set; }

    /// <summary>
    /// Size, 1 for the game's size
    /// </summary>
    public double Scale { get; set; } = 1;

    /// <summary>
    /// Color and opacity as #rrggbbaa; null keeps the part's own
    /// </summary>
    public string Color { get; set; }

    /// <summary>
    /// Middle of the part on the screen, 0 to 1 from the left and from the top; null keeps it where the game has it
    /// </summary>
    public double? X { get; set; }
    public double? Y { get; set; }

    /// <summary>
    /// The parts a skin can place, with the HUD nodes that show them, the first being the one to place
    /// </summary>
    public static readonly Dictionary<string, string[]> PARTS = new()
    {
        ["ComboRing"] = ["PanelLeft/PanelLeftViewport/MultiplierProgress", "PanelLeft/PanelLeftViewport/Multiplier"],
        ["Pauses"] = ["PanelLeft/PanelLeftViewport/Pauses"],
        ["Grade"] = ["PanelLeft/PanelLeftViewport/Grade"],
        ["Accuracy"] = ["PanelRight/PanelRightViewport/Accuracy"],
        ["Score"] = ["PanelLeft/PanelLeftViewport/Score"],
        ["Misses"] = ["PanelRight/PanelRightViewport/Misses", "PanelRight/PanelRightViewport/MissesIcon"],
        ["Notes"] = ["PanelRight/PanelRightViewport/Hits", "PanelRight/PanelRightViewport/HitsIcon"],
        ["Title"] = ["Title/Label"],
        ["ProgressBar"] = ["ProgressBar", "Progress/Label"],
        ["Health"] = ["Health"],
        ["Combo"] = ["Combo/Label"],
    };
}
