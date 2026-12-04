using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;

/// <summary>
/// Turns a Steam Rhythia skin pack (.rhs) into a Rhythia Plus skin. An .rhs file is a zip with a settings file and
/// folders for the cursor, cursor trail, border, note image, colorset, font and backgrounds. All of them are carried over.
/// From the settings, colors and opacities are baked into the skin's images, HUD parts to hide and text colors go into its
/// style, and gameplay settings Rhythia Plus has too can be applied to a profile. Not possible: video backgrounds (the
/// engine only plays Ogg Theora), borders or colorsets built into Steam Rhythia, which the file only names, and settings
/// without a counterpart (hit effects, half ghost, chevron and ray backgrounds, panel layout, text sizes).
/// </summary>
public static partial class RhsSkin
{
    /// <summary>
    /// Marks a skin folder made from an .rhs file, so installing the same pack again replaces it instead of making a copy
    /// </summary>
    public const string MARKER_FILE = "rhs_source.txt";

    private const long max_entry_bytes = 32L * 1024 * 1024;

    // Background videos in packs reach about 65 MB
    private const int max_background_layers = 16;
    private const long max_video_bytes = 160L * 1024 * 1024;

    private static readonly string[] image_extensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tga"];
    private static readonly string[] font_extensions = [".ttf", ".otf"];

    /// <summary>
    /// Pack settings with a Rhythia Plus equivalent: pack key, setting, and the factor between their scales
    /// </summary>
    private static readonly (string Pack, Func<SettingsProfile, SettingsItem<double>> Setting, double Factor)[] number_settings =
    [
        ("ApproachRate", settings => settings.ApproachRate, 1),
        // Same scale as the parallax of Rhythia Nightly, which the Nightly profile import converts the same way
        ("Parallax", settings => settings.CameraParallax, 0.025),
        ("SpawnDistance", settings => settings.ApproachDistance, 1),
        ("CameraFov", settings => settings.FoV, 1),
        // Steam's note scale 1 is the size of a default note, which is 0.875 here
        ("NoteScale", settings => settings.NoteSize, 0.875),
        ("NoteOpacity", settings => settings.NoteOpacity, 1),
        // A fraction of the approach in the pack, a percentage here
        ("FadeLength", settings => settings.FadeIn, 100),
        ("CursorScale", settings => settings.CursorScale, 1),
        ("CursorOpacity", settings => settings.CursorOpacity, 1),
        ("CursorRotation", settings => settings.CursorRotation, 1),
        ("CursorTrailFadeTimeSeconds", settings => settings.TrailTime, 1),
    ];

    private static readonly (string Pack, Func<SettingsProfile, SettingsItem<bool>> Setting)[] flag_settings =
    [
        ("PushBack", settings => settings.Pushback),
        ("HalfGhost", settings => settings.HalfGhost),
        ("PlayfieldGridEnabled", settings => settings.GridGuides),
        ("CursorTrailEnabled", settings => settings.CursorTrail),
        ("DeathSlowdown", settings => settings.DeathSlowdown),
        ("ReplayOverlayEnabled", settings => settings.ReplayOverlay),
    ];

    /// <summary>
    /// What a skin pack contained
    /// </summary>
    public sealed class Contents
    {
        public Image Cursor;
        public Image Border;
        public Image Note;
        public Image CursorTrail;

        /// <summary>
        /// The note's 3D model as a Wavefront .obj file, made in the Note Builder of the pack's game, and its material
        /// file when the pack has one
        /// </summary>
        public byte[] NoteModel;
        public byte[] NoteMaterial;

        /// <summary>
        /// The pack's hit and miss sounds, each an mp3, ogg or wav file
        /// </summary>
        public byte[] HitSound;
        public byte[] MissSound;

        /// <summary>
        /// The first background picture, or null
        /// </summary>
        public Image Background => Backgrounds.Select(background => background.Image).FirstOrDefault(image => image != null);

        /// <summary>
        /// The background's layers, bottom first, each with its picture (null for the video)
        /// </summary>
        public List<(BackgroundLayer Layer, Image Image)> Backgrounds = [];
        public List<Color> Colors = [];

        /// <summary>
        /// Font file for the in-game HUD, and its extension
        /// </summary>
        public byte[] Font;
        public string FontExtension;

        /// <summary>
        /// The pack's settings: name and value
        /// </summary>
        public Dictionary<string, JsonElement> Settings = [];

        /// <summary>
        /// True when the background is a video, which only plays where <see cref="VideoBackground.Supported"/>
        /// </summary>
        public bool HasVideoBackground;

        /// <summary>
        /// The background video file, and its extension
        /// </summary>
        public byte[] Video;
        public string VideoExtension;

        /// <summary>
        /// HUD parts to hide, text colors and the like, from the pack's settings
        /// </summary>
        public SkinStyle Style = new();

        /// <summary>
        /// The space closest to the pack's background effect, or null when the pack has none set
        /// </summary>
        public string GameSpace;

        public bool IsEmpty =>
            Cursor == null
            && Border == null
            && Note == null
            && NoteModel == null
            && HitSound == null
            && MissSound == null
            && CursorTrail == null
            && Backgrounds.Count == 0
            && Colors.Count == 0
            && Font == null
            && Video == null
            && Settings.Count == 0;
    }

    /// <summary>
    /// Reads the parts of an .rhs file that Rhythia Plus can use. Throws when <paramref name="data"/> is not a skin pack.
    /// </summary>
    public static Contents Read(byte[] data)
    {
        using var archive = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);

        if (archive.GetEntry("config") == null)
        {
            throw new InvalidDataException("Not a Rhythia skin pack");
        }

        var contents = new Contents
        {
            Cursor = readImage(archive, "cursorSkin/"),
            Border = readImage(archive, "borderSkin/"),
            Note = readImage(archive, "noteSkin/"),
            CursorTrail = readImage(archive, "cursorTrailSkin/"),
        };

        readNoteModel(archive, contents);
        contents.HitSound = readSound(archive, "hitSound/");
        contents.MissSound = readSound(archive, "missSound/");

        ZipArchiveEntry colorSet = entriesIn(archive, "colorSet/").FirstOrDefault();

        if (colorSet != null)
        {
            contents.Colors = ParseColors(Encoding.UTF8.GetString(readEntry(colorSet)));
        }

        ZipArchiveEntry font = entriesIn(archive, "interfaceFont/").FirstOrDefault(entry => hasExtension(entry, font_extensions));

        if (font != null)
        {
            byte[] fontData = readEntry(font);

            if (isFont(fontData))
            {
                contents.Font = fontData;
                contents.FontExtension = Path.GetExtension(font.Name).ToLowerInvariant();
            }
        }

        contents.Settings = readSettings(archive.GetEntry("config"));
        contents.Style = readStyle(contents.Settings);
        readBackgrounds(archive, contents);
        contents.GameSpace = readGameSpace(contents.Settings);

        return contents;
    }

    /// <summary>
    /// Installs <paramref name="data"/> as a skin named after <paramref name="name"/>, based on the default skin.
    /// Returns the skin's folder name.
    /// </summary>
    public static string Install(byte[] data, string name, string sourceId, out Contents contents)
    {
        contents = Read(data);

        if (contents.IsEmpty)
        {
            throw new InvalidDataException("The skin pack has nothing Rhythia Plus can use");
        }

        string skins = $"{Constants.USER_FOLDER}/skins";
        string skinName = freeSkinName(skins, sanitize(name), sourceId);

        // The skin is built in a folder of its own and swapped in at the end, so a failed install never leaves the skin
        // it replaces half deleted. That folder is outside the skins folder, where it would show as a skin; what an
        // earlier failed install left there is cleared first.
        string staging = $"{Constants.USER_FOLDER}/cache/skin_install";
        tryDeleteDirectory(staging);
        string target = $"{staging}/{Guid.NewGuid():N}";

        CopyDirectory($"{skins}/default", target);
        File.Delete($"{target}/config.toml");
        File.WriteAllText($"{target}/{MARKER_FILE}", sourceId ?? "");

        Directory.CreateDirectory($"{target}/game");
        contents.Cursor?.SavePng($"{target}/game/cursor.png");
        contents.Border?.SavePng($"{target}/game/grid.png");
        if (contents.NoteModel != null)
        {
            // A model without its material file gets a plain white one, which the note colors tint
            File.WriteAllBytes($"{target}/{SkinManager.NOTE_MODEL}", contents.NoteModel);
            File.WriteAllBytes(
                $"{target}/{Path.ChangeExtension(SkinManager.NOTE_MODEL, ".mtl")}",
                contents.NoteMaterial ?? "newmtl Material\nKd 1.000000 1.000000 1.000000\nd 1\n"u8.ToArray()
            );
        }
        else
        {
            contents.Note?.SavePng($"{target}/{SkinManager.NOTE_IMAGE}");
        }
        contents.CursorTrail?.SavePng($"{target}/game/cursor_trail.png");

        // The skin's sounds keep the names the game looks for; it tells the formats apart by their content
        if (contents.HitSound != null)
        {
            File.WriteAllBytes($"{target}/hit.mp3", contents.HitSound);
        }

        if (contents.MissSound != null)
        {
            File.WriteAllBytes($"{target}/miss.mp3", contents.MissSound);
        }
        Directory.CreateDirectory($"{target}/{SkinManager.BACKGROUND_FOLDER}");

        foreach ((BackgroundLayer layer, Image image) in contents.Backgrounds)
        {
            image?.SavePng($"{target}/{layer.File}");
        }

        if (contents.Video != null)
        {
            File.WriteAllBytes($"{target}/{SkinManager.BACKGROUND_VIDEO}{contents.VideoExtension}", contents.Video);
        }

        if (contents.Font != null)
        {
            File.WriteAllBytes($"{target}/{SkinManager.FONT_FILE}{contents.FontExtension}", contents.Font);
        }

        tintImages(target, contents.Settings);

        if (!contents.Style.IsEmpty)
        {
            contents.Style.Save($"{target}/{SkinManager.STYLE_FILE}");
        }

        string config = File.Exists($"{skins}/default/config.toml") ? File.ReadAllText($"{skins}/default/config.toml") : "";

        if (contents.Colors.Count > 0)
        {
            string colorsets = $"{Constants.USER_FOLDER}/colorsets";
            Directory.CreateDirectory(colorsets);
            File.WriteAllText($"{colorsets}/{skinName}.txt", string.Join(",", contents.Colors.Select(color => color.ToHtml(false))));

            config = setConfigLine(config, "note_colors", skinName);
        }

        if (contents.GameSpace != null)
        {
            config = setConfigLine(config, "game_space", contents.GameSpace);
        }

        if (config != "")
        {
            File.WriteAllText($"{target}/config.toml", config);
        }

        replaceDirectory(target, $"{skins}/{skinName}", staging);

        return skinName;
    }

    /// <summary>
    /// Puts the finished folder <paramref name="built"/> in place of <paramref name="folder"/>. The old folder is moved
    /// away whole into <paramref name="staging"/> first: when it cannot be, because a file in it is open, it stays as it
    /// was and this throws.
    /// </summary>
    private static void replaceDirectory(string built, string folder, string staging)
    {
        string old = null;

        if (Directory.Exists(folder))
        {
            // A background video playing from the old skin keeps its file open
            VideoBackground.CloseFolder(folder);
            old = $"{staging}/{Guid.NewGuid():N}";
            Directory.Move(folder, old);
        }

        try
        {
            Directory.Move(built, folder);
        }
        catch
        {
            if (old != null)
            {
                Directory.Move(old, folder);
            }

            throw;
        }

        if (old != null)
        {
            tryDeleteDirectory(old);
        }
    }

    /// <summary>
    /// Deletes a folder that is only in the way; one that cannot be deleted now is left for the next try
    /// </summary>
    private static void tryDeleteDirectory(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Logger.Log($"Could not delete {folder}: {exception.Message}");
        }
    }

    /// <summary>
    /// Sets the pack's settings that Rhythia Plus has as well, within each setting's range. Returns how many were set.
    /// </summary>
    public static int ApplySettings(Contents contents, SettingsProfile settings)
    {
        int applied = 0;

        foreach ((string key, Func<SettingsProfile, SettingsItem<double>> setting, double factor) in number_settings)
        {
            if (!contents.Settings.TryGetValue(key, out JsonElement value) || value.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            SettingsItem<double> item = setting(settings);
            double number = value.GetDouble() * factor;

            if (item.Slider != null)
            {
                number = Math.Clamp(number, item.Slider.MinValue, item.Slider.MaxValue);
            }

            if (double.IsFinite(number))
            {
                item.Value = number;
                applied++;
            }
        }

        foreach ((string key, Func<SettingsProfile, SettingsItem<bool>> setting) in flag_settings)
        {
            if (flag(contents.Settings, key) is bool value)
            {
                setting(settings).Value = value;
                applied++;
            }
        }

        // The background either lights up in the hit note's color or keeps its own color
        if (flag(contents.Settings, "BackgroundAccentFromHitNote") == true)
        {
            settings.CustomSpaceColor.Value = false;
            settings.SpaceHitEffects.Value = true;
            applied++;
        }
        else if (
            (
                (contents.GameSpace is "tunnel" or "grid" or "waves" ? rgb(contents.Settings, "BackgroundAccent") : null)
                ?? rgb(contents.Settings, "Background")
            )
            is Color background
        )
        {
            // A background effect takes the accent color; the background color fills the screen under it
            settings.SpaceColor.Value = background;
            settings.CustomSpaceColor.Value = true;
            applied++;
        }

        if (contents.GameSpace != null)
        {
            settings.GameSpace.Value = "skin";
            applied++;
        }

        return applied;
    }

    /// <summary>
    /// Reads colors from a colorset file: hex colors separated by commas or new lines
    /// </summary>
    public static List<Color> ParseColors(string text) =>
        [
            .. text.ReplaceLineEndings(",")
                .Split(',')
                .Select(entry => entry.Trim())
                .Where(entry => entry != "" && Color.HtmlIsValid(entry))
                .Select(entry => Color.FromHtml(entry)),
        ];

    public static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (string file in Directory.GetFiles(source))
        {
            if (!file.EndsWith(".import", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            }
        }

        foreach (string directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    /// <summary>
    /// The folder name to install into: the pack's own earlier install, or a name no other skin uses
    /// </summary>
    private static string freeSkinName(string skins, string name, string sourceId)
    {
        for (int number = 1; ; number++)
        {
            string candidate = number == 1 ? name : $"{name} ({number})";
            string folder = $"{skins}/{candidate}";

            if (!Directory.Exists(folder))
            {
                return candidate;
            }

            string marker = $"{folder}/{MARKER_FILE}";

            if (File.Exists(marker) && File.ReadAllText(marker) == (sourceId ?? ""))
            {
                return candidate;
            }
        }
    }

    private static string sanitize(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = (name ?? "").Replace(invalid.ToString(), "");
        }

        name = name.Trim().Trim('.');

        // Never take the name of a built-in skin, even one the player deleted
        return name == "" || name.Equals("default", StringComparison.OrdinalIgnoreCase) || name.Equals("legacy", StringComparison.OrdinalIgnoreCase)
            ? $"rhs {name}".Trim()
            : name;
    }

    /// <summary>
    /// HUD parts the pack turns off, its text and combo colors, panel opacity and trail shrinking
    /// </summary>
    private static SkinStyle readStyle(Dictionary<string, JsonElement> settings)
    {
        var style = new SkinStyle();

        void hideWhenOff(string key, params string[] parts)
        {
            if (flag(settings, key) == false)
            {
                style.Hidden.AddRange(parts);
            }
        }

        hideWhenOff("HealthBarEnabled", "Health");
        hideWhenOff("SongProgressBarEnabled", "ProgressBar");
        hideWhenOff("SongInfoEnabled", "Title", "Time");
        hideWhenOff("LeftPanelComboRingEnabled", "ComboRing");
        hideWhenOff("LeftPanelAccuracyEnabled", "Accuracy");
        hideWhenOff("RightPanelMissesEnabled", "Misses");
        hideWhenOff("RightPanelNotesEnabled", "Hits", "Notes");

        // Score and points are the same number here, so it only goes when the pack turns off both
        if (flag(settings, "RightPanelScoreEnabled") == false && flag(settings, "RightPanelPointsEnabled") != true)
        {
            style.Hidden.Add("Score");
        }

        if (flag(settings, "GameSceneDisableGui") == true)
        {
            style.Hidden.AddRange(["PanelLeft", "PanelRight", "Health", "ProgressBar", "Time", "Title", "Combo"]);
        }

        style.Hidden = [.. style.Hidden.Distinct()];
        style.TextColor = rgb(settings, "InterfaceTextColor")?.ToHtml(false);

        if (rgb(settings, "PlayfieldComboTextColor") is Color combo)
        {
            combo.A = (float)Math.Clamp(number(settings, "PlayfieldComboTextOpacity") ?? 1, 0, 1);
            style.ComboColor = combo.ToHtml(true);
        }

        if (rgb(settings, "ComboRingColor") is Color ring)
        {
            ring.A = (float)Math.Clamp(number(settings, "ComboRingOpacity") ?? 1, 0, 1);
            style.ComboRingColor = ring.ToHtml(true);
        }

        if (number(settings, "PanelOpacity") is double panelOpacity)
        {
            style.PanelOpacity = Math.Clamp(panelOpacity, 0, 1);
        }

        style.TrailShrink = flag(settings, "CursorTrailShrinkOverTime") == true;

        if (
            flag(settings, "CursorTrailGradientEnabled") == true
            && settings.TryGetValue("CursorTrailGradient", out JsonElement gradient)
            && gradient.ValueKind == JsonValueKind.Array
        )
        {
            style.TrailGradient =
            [
                .. gradient
                    .EnumerateArray()
                    .Where(stop => stop.ValueKind == JsonValueKind.Object)
                    .Select(stop => stop.EnumerateObject().ToDictionary(property => property.Name, property => property.Value))
                    .OrderBy(stop => number(stop, "Position") ?? 0)
                    .Select(stop => rgb(stop, "")?.ToHtml(false))
                    .Where(color => color != null),
            ];
        }

        if (settings.TryGetValue("HitEffect", out JsonElement hitEffect) && hitEffect.ValueKind == JsonValueKind.String)
        {
            string effect = hitEffect.GetString()?.ToLowerInvariant();
            style.HitEffect = effect is "splash" or "break" ? effect : null;
        }

        style.HitEffectColor = rgb(settings, "HitEffectColor")?.ToHtml(false);
        style.SplashRadius = number(settings, "SplashEffectRadius") ?? style.SplashRadius;
        style.SplashThickness = number(settings, "SplashEffectThickness") ?? style.SplashThickness;
        style.SplashOpacity = number(settings, "SplashEffectOpacity") ?? style.SplashOpacity;
        style.BreakSpeed = number(settings, "BreakEffectSpeed") ?? style.BreakSpeed;
        style.BreakStartOpacity = number(settings, "BreakEffectStartOpacity") ?? style.BreakStartOpacity;
        style.BreakFallSpeed = number(settings, "BreakEffectFallSpeed") ?? style.BreakFallSpeed;
        style.BreakPieces = (int)Math.Clamp(number(settings, "BreakEffectPieceCount") ?? style.BreakPieces, 1, 16);
        style.BreakRandomness = number(settings, "BreakEffectRandomization") ?? style.BreakRandomness;

        style.Chevrons = flag(settings, "BackgroundChevronEnabled") == true;
        style.ChevronOpacity = number(settings, "BackgroundChevronOpacity") ?? style.ChevronOpacity;
        style.ChevronWidth = number(settings, "BackgroundChevronWidth") ?? style.ChevronWidth;
        style.ChevronGap = number(settings, "BackgroundChevronGap") ?? style.ChevronGap;
        style.ChevronSpeed = number(settings, "BackgroundChevronSpeedMultiplier") ?? style.ChevronSpeed;
        style.ChevronSmallSize = number(settings, "BackgroundChevronSmallSize") ?? style.ChevronSmallSize;
        style.ChevronLargeSize = number(settings, "BackgroundChevronLargeSize") ?? style.ChevronLargeSize;
        style.Rays = flag(settings, "BackgroundRaysEnabled") == true;
        style.RaysIntensity = number(settings, "BackgroundRaysIntensity") ?? style.RaysIntensity;
        style.RaysOpacity = number(settings, "BackgroundRaysOpacity") ?? style.RaysOpacity;
        style.RaysWidth = number(settings, "BackgroundRaysWidth") ?? style.RaysWidth;
        style.AccentColor = rgb(settings, "BackgroundAccent")?.ToHtml(false);
        style.AccentFromHitNote = flag(settings, "BackgroundAccentFromHitNote") == true;

        style.PanelGap = number(settings, "PanelGap") ?? 0;
        style.PanelAngle = number(settings, "PanelAngle");
        style.TextScale = Math.Clamp(number(settings, "InterfaceValuesFontSize") ?? 1, 0.25, 4);
        style.ComboSize = Math.Clamp(number(settings, "PlayfieldComboTextFontSize") ?? 100, 10, 400);
        style.ComboPosition = number(settings, "PlayfieldComboTextVerticalPositionPercent");
        style.ShowGrade = flag(settings, "LeftPanelGradeEnabled") == true;
        style.ShowPauses = flag(settings, "LeftPanelPausesEnabled") == true;
        readLayout(settings, style);
        style.BackgroundColor = rgb(settings, "Background")?.ToHtml(false);
        style.FailVignetteColor = rgb(settings, "FailVignetteColor")?.ToHtml(false);
        style.FailVignetteOpacity = Math.Clamp(
            number(settings, "FailVignetteOpacity") is double vignette && double.IsFinite(vignette) ? vignette : 0,
            0,
            1
        );
        style.SpaceOpacity = Math.Clamp(
            readGameSpace(settings) switch
            {
                "tunnel" => number(settings, "BackgroundTunnelOpacity") ?? 1,
                "grid" => number(settings, "BackgroundGridOpacity") ?? 1,
                "waves" => number(settings, "BackgroundSineOpacity") ?? 1,
                _ => 0,
            },
            0,
            1
        );

        if (readGameSpace(settings) == "grid")
        {
            style.GridCellSize = Math.Clamp(number(settings, "BackgroundGridCellSize") ?? style.GridCellSize, 40, 4000);
            style.GridCenterGap = Math.Clamp(number(settings, "BackgroundGridCenterGap") ?? style.GridCenterGap, 100, 10000);
            style.GridSpeed = Math.Clamp(number(settings, "BackgroundGridSpeedMultiplier") ?? style.GridSpeed, 0, 10);
            style.GridFadeFalloff = Math.Clamp(number(settings, "BackgroundGridFadeFalloff") ?? style.GridFadeFalloff, 0.05, 10);
        }

        return style;
    }

    /// <summary>
    /// The HUD parts of the pack's layout list, by their number there; null for parts this game does not have (the
    /// points, which the score stands in for, and the two lines under the health bar)
    /// </summary>
    private static readonly string[] layout_parts =
    [
        "ComboRing",
        "Pauses",
        "Grade",
        "Accuracy",
        "Score",
        null,
        "Misses",
        "Notes",
        "Title",
        "ProgressBar",
        "Health",
        null,
        null,
        "Combo",
    ];

    /// <summary>
    /// Opacity the pack's game gives its bars, which a bar in the layout list starts with
    /// </summary>
    private const double bar_opacity = 220.0 / 255;

    /// <summary>
    /// The entries of the pack's HUD layout list, each with its part's number in Id
    /// </summary>
    private static IEnumerable<Dictionary<string, JsonElement>> layoutEntries(Dictionary<string, JsonElement> settings)
    {
        if (!settings.TryGetValue("InterfaceLayout", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return list.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object)
            .Select(item => item.EnumerateObject().ToDictionary(property => property.Name, property => property.Value));
    }

    /// <summary>
    /// Color and opacity the pack's layout list gives the part with number <paramref name="id"/>, if any
    /// </summary>
    private static Color? layoutColor(Dictionary<string, JsonElement> settings, int id)
    {
        Dictionary<string, JsonElement> entry = layoutEntries(settings).FirstOrDefault(entry => number(entry, "Id") == id);

        if (entry == null || flag(entry, "Hidden") == true)
        {
            return null;
        }

        Color? color = rgb(entry, "");
        double? opacity = number(entry, "Opacity");

        if (color == null && opacity == null)
        {
            return null;
        }

        Color result = color ?? Colors.White;
        result.A = (float)Math.Clamp(opacity is double value && double.IsFinite(value) ? value : 1, 0, 1);

        return result;
    }

    /// <summary>
    /// Reads where the pack puts its HUD parts, their sizes and colors, and the parts it hides. Parts the pack moves
    /// to the other side panel stay in their own.
    /// </summary>
    private static void readLayout(Dictionary<string, JsonElement> settings, SkinStyle style)
    {
        // The score shows the points when the pack has those instead, so it goes where the points go
        bool scoreForPoints = flag(settings, "RightPanelScoreEnabled") == false && flag(settings, "RightPanelPointsEnabled") == true;

        foreach (Dictionary<string, JsonElement> entry in layoutEntries(settings))
        {
            string part = number(entry, "Id") switch
            {
                4 when scoreForPoints => null,
                5 when scoreForPoints => "Score",
                double id when id >= 0 && id < layout_parts.Length && id == Math.Floor(id) => layout_parts[(int)id],
                _ => null,
            };

            if (part == null)
            {
                continue;
            }

            if (flag(entry, "Hidden") == true)
            {
                switch (part)
                {
                    case "Grade":
                        style.ShowGrade = false;
                        break;
                    case "Pauses":
                        style.ShowPauses = false;
                        break;
                    case "Notes":
                        style.Hidden.AddRange(["Hits", "Notes"]);
                        break;
                    default:
                        style.Hidden.Add(part);
                        break;
                }

                continue;
            }

            var element = new HudElement { Part = part };

            if (number(entry, "Scale") is double scale && double.IsFinite(scale) && scale > 0)
            {
                element.Scale = Math.Clamp(scale, 0.1, 5);
            }

            if (layoutColor(settings, (int)number(entry, "Id")) is Color color)
            {
                // The bars get their color in their images, and the combo and its ring have their own colors already
                switch (part)
                {
                    case "ProgressBar" or "Health":
                        break;
                    case "Combo":
                        style.ComboColor = color.ToHtml(true);
                        break;
                    case "ComboRing":
                        style.ComboRingColor = color.ToHtml(true);
                        break;
                    default:
                        element.Color = color.ToHtml(true);
                        break;
                }
            }

            if (
                flag(entry, "ScreenSpace") == true
                && number(entry, "X") is double x
                && number(entry, "Y") is double y
                && double.IsFinite(x)
                && double.IsFinite(y)
            )
            {
                element.X = Math.Clamp(x, -0.5, 1.5);
                element.Y = Math.Clamp(y, -0.5, 1.5);
            }

            if (element.Scale != 1 || element.Color != null || element.X != null)
            {
                style.Layout.Add(element);
            }
        }

        style.Hidden = [.. style.Hidden.Distinct()];
    }

    /// <summary>
    /// Reads the background's layers: the pack lists each picture's place in its settings, and keeps picture number N
    /// in the folder backgrounds/N. Packs without that list get their first picture filling the screen. Of videos,
    /// only the first plays.
    /// </summary>
    private static void readBackgrounds(ZipArchive archive, Contents contents)
    {
        List<Dictionary<string, JsonElement>> placements = [];

        if (contents.Settings.TryGetValue("BackgroundImages", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
        {
            placements =
            [
                .. list.EnumerateArray()
                    .Select(item =>
                        item.ValueKind == JsonValueKind.Object
                            ? item.EnumerateObject().ToDictionary(property => property.Name, property => property.Value)
                            : []
                    ),
            ];
        }

        if (placements.Count == 0)
        {
            placements.Add([]);
        }

        for (int i = 0; i < placements.Count && i < max_background_layers; i++)
        {
            string folder =
                placements.Count == 1 && !archive.Entries.Any(entry => entry.FullName.StartsWith("backgrounds/0/", StringComparison.Ordinal))
                    ? "backgrounds/"
                    : $"backgrounds/{i}/";
            BackgroundLayer layer = readLayer(placements[i]);
            Image image = readImage(archive, folder);

            if (image != null)
            {
                layer.File = $"{SkinManager.BACKGROUND_FOLDER}/{i}.png";
                contents.Backgrounds.Add((layer, image));
                continue;
            }

            ZipArchiveEntry video = entriesIn(archive, folder).FirstOrDefault(entry => hasExtension(entry, SkinManager.VIDEO_EXTENSIONS));

            if (video != null && contents.Video == null)
            {
                contents.HasVideoBackground = true;
                contents.Video = readEntry(video, max_video_bytes);
                contents.VideoExtension = Path.GetExtension(video.Name).ToLowerInvariant();
                layer.File = BackgroundLayer.VIDEO;
                contents.Backgrounds.Add((layer, null));
            }
        }

        contents.Style.Backgrounds = [.. contents.Backgrounds.Select(background => background.Layer)];
    }

    /// <summary>
    /// Where and how the pack shows one background picture
    /// </summary>
    private static BackgroundLayer readLayer(Dictionary<string, JsonElement> placement)
    {
        static double finite(double? value, double fallback) => value is double number && double.IsFinite(number) ? number : fallback;

        Color? tint = rgb(placement, "Tint");

        return new BackgroundLayer
        {
            // The pack's numbers: 0 fills the box and cuts off what sticks out, 1 stretches the picture to its box,
            // anything else shows all of it
            Fit = number(placement, "Fit") switch
            {
                0 or null => "cover",
                1 => "stretch",
                _ => "contain",
            },
            CenterX = finite(number(placement, "CenterX"), 0.5),
            CenterY = finite(number(placement, "CenterY"), 0.5),
            Width = finite(number(placement, "ScaleX"), 1),
            Height = finite(number(placement, "ScaleY"), 1),
            Rotation = finite(number(placement, "Rotation"), 0),
            Flip = flag(placement, "FlipHorizontal") == true,
            Tint = tint is Color color && color != Colors.White ? color.ToHtml(false) : null,
            Opacity = Math.Clamp(finite(number(placement, "TintOpacity"), 1), 0, 1),
            InSpace = number(placement, "Placement") == 1,
            SpaceX = finite(number(placement, "SpaceX"), 0),
            SpaceY = finite(number(placement, "SpaceY"), 0),
            SpaceWidth = finite(number(placement, "SpaceWidth"), 8),
            SpaceHeight = finite(number(placement, "SpaceHeight"), 8),
        };
    }

    /// <summary>
    /// The space that looks most like the pack's background effect: tunnel, grid, waves for the sine wave, or a
    /// plain color when it has none on. Chevrons and rays have no counterpart and also give a plain color.
    /// </summary>
    private static string readGameSpace(Dictionary<string, JsonElement> settings)
    {
        if (flag(settings, "BackgroundTunnelEnabled") == true)
        {
            return "tunnel";
        }

        if (flag(settings, "BackgroundGridEnabled") == true)
        {
            return "grid";
        }

        if (flag(settings, "BackgroundSineEnabled") == true)
        {
            return "waves";
        }

        return settings.ContainsKey("BackgroundTunnelEnabled") ? "solid" : null;
    }

    /// <summary>
    /// Colors the skin's images the way the pack colors them: cursor, trail, border, background, health and progress
    /// bars, panel backgrounds and the miss effect
    /// </summary>
    private static void tintImages(string skin, Dictionary<string, JsonElement> settings)
    {
        string game = $"{skin}/game";
        Color? cursor = rgb(settings, "CursorColor");

        editImage($"{game}/cursor.png", cursor, null, 1);

        // Without its own trail image the trail is the cursor, so it gets a copy to color on its own
        Color? trail = flag(settings, "CursorTrailInheritFromCursor") == false ? rgb(settings, "CursorTrailColor") : cursor;
        double trailOpacity = number(settings, "CursorTrailOpacity") ?? 1;

        if (!File.Exists($"{game}/cursor_trail.png") && File.Exists($"{game}/cursor.png") && (trail != null || trailOpacity < 1))
        {
            File.Copy($"{game}/cursor.png", $"{game}/cursor_trail.png");
            trail = trail == cursor ? null : trail;
        }

        editImage($"{game}/cursor_trail.png", trail, null, trailOpacity);
        editImage($"{game}/grid.png", rgb(settings, "BorderColor"), null, number(settings, "BorderOpacity") ?? 1);
        editImage($"{game}/grid_guides.png", rgb(settings, "PlayfieldGridColor"), null, number(settings, "PlayfieldGridOpacity") ?? 1);
        // A bar's color in the layout list is the one the pack's game shows, over the older bar settings
        Color? healthLayout = layoutColor(settings, 10);
        Color? health = healthLayout is Color healthColor ? new Color(healthColor, 1) : rgb(settings, "HealthBarColor");
        double healthOpacity = (number(settings, "HealthBarAlpha") ?? 1) * barOpacity(healthLayout);
        editImage($"{game}/health.png", null, health, healthOpacity);

        // The game's own health bar has a red track, which would tint a bar in the pack's color; it gets the dark
        // track of the progress bar instead
        if (health != null)
        {
            editImage($"{game}/health_background.png", null, new Color(40 / 255f, 40 / 255f, 40 / 255f), healthOpacity);
        }

        Color? progressLayout = layoutColor(settings, 9);
        Color? progress = progressLayout is Color progressColor ? new Color(progressColor, 1) : rgb(settings, "SongProgressBarColor");
        editImage($"{game}/progress.png", null, progress, (number(settings, "SongProgressBarAlpha") ?? 1) * barOpacity(progressLayout));

        Color? panel = rgb(settings, "PanelColor");
        double panelBackground = number(settings, "PanelBackgroundOpacity") ?? 1;
        editImage($"{game}/panel_left_background.png", panel, null, panelBackground);
        editImage($"{game}/panel_right_background.png", panel, null, panelBackground);
        editImage($"{game}/miss_feedback.png", null, null, number(settings, "MissEffectOpacity") ?? 1);
    }

    /// <summary>
    /// How much a bar's opacity in the layout list fades it, next to the opacity bars start with
    /// </summary>
    private static double barOpacity(Color? layout) => layout is Color color ? Math.Clamp(color.A / bar_opacity, 0, 1) : 1;

    /// <summary>
    /// Multiplies an image by a color, or gives every pixel one color, and scales its opacity. Does nothing when that
    /// would not change it.
    /// </summary>
    private static void editImage(string path, Color? multiply, Color? recolor, double opacity)
    {
        if (multiply == Colors.White)
        {
            multiply = null;
        }

        float alpha = (float)Math.Clamp(double.IsFinite(opacity) ? opacity : 1, 0, 1);

        if (!File.Exists(path) || (multiply == null && recolor == null && alpha >= 1))
        {
            return;
        }

        byte[] data = File.ReadAllBytes(path);
        Image image = ImageTooLarge(data) ? null : util.Misc.LoadImageFromBuffer(data);

        if (image == null || ImageTooLarge(image))
        {
            return;
        }

        if (image.IsCompressed())
        {
            image.Decompress();
        }

        image.Convert(Image.Format.Rgba8);
        byte[] pixels = image.GetData();

        for (int i = 0; i < pixels.Length; i += 4)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                if (recolor is Color target)
                {
                    pixels[i + channel] = (byte)Math.Round(target[channel] * 255);
                }
                else if (multiply is Color factor)
                {
                    pixels[i + channel] = (byte)Math.Round(pixels[i + channel] * factor[channel]);
                }
            }

            pixels[i + 3] = (byte)Math.Round(pixels[i + 3] * alpha);
        }

        Image.CreateFromData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgba8, pixels).SavePng(path);
    }

    private static double? number(Dictionary<string, JsonElement> settings, string key) =>
        settings.TryGetValue(key, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    private static bool? flag(Dictionary<string, JsonElement> settings, string key) =>
        settings.TryGetValue(key, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    /// <summary>
    /// A color from the pack's three settings <paramref name="prefix"/>Red, Green and Blue, each 0 to 255
    /// </summary>
    private static Color? rgb(Dictionary<string, JsonElement> settings, string prefix)
    {
        if (
            number(settings, $"{prefix}Red") is not double red
            || number(settings, $"{prefix}Green") is not double green
            || number(settings, $"{prefix}Blue") is not double blue
        )
        {
            return null;
        }

        static float channel(double value) => (float)Math.Clamp(value / 255, 0, 1);

        return new Color(channel(red), channel(green), channel(blue));
    }

    /// <summary>
    /// Sets <paramref name="key"/> in a skin's config.toml text, adding the line when it is missing
    /// </summary>
    private static string setConfigLine(string config, string key, string value)
    {
        string line = $"{key} = \"{value.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
        var pattern = new Regex($"^{Regex.Escape(key)}\\s*=.*$", RegexOptions.Multiline);

        return pattern.IsMatch(config) ? pattern.Replace(config, line, 1) : $"{config.TrimEnd()}\n{line}\n".TrimStart();
    }

    private static IEnumerable<ZipArchiveEntry> entriesIn(ZipArchive archive, string folder) =>
        archive.Entries.Where(entry => entry.FullName.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && entry.Name != "");

    private static Dictionary<string, JsonElement> readSettings(ZipArchiveEntry config)
    {
        Dictionary<string, JsonElement> settings = [];

        try
        {
            using JsonDocument document = JsonDocument.Parse(readEntry(config));

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return settings;
            }

            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object && property.Value.TryGetProperty("Value", out JsonElement value))
                {
                    settings[property.Name] = value.Clone();
                }
            }
        }
        catch (JsonException)
        {
            // A pack with unreadable settings still has its images
        }

        return settings;
    }

    private static bool hasExtension(ZipArchiveEntry entry, string[] extensions) =>
        extensions.Contains(Path.GetExtension(entry.Name).ToLowerInvariant());

    /// <summary>
    /// TrueType or OpenType font data
    /// </summary>
    private static bool isFont(byte[] data) =>
        data.Length > 4
        && ((data[0] == 0 && data[1] == 1 && data[2] == 0 && data[3] == 0) || Encoding.ASCII.GetString(data, 0, 4) is "OTTO" or "true" or "ttcf");

    /// <summary>
    /// The note's 3D model, when the pack's note is one: a text .obj file with points and faces, like the Note Builder
    /// of the pack's game exports, centred and 2 wide like the game's own note models
    /// </summary>
    private static void readNoteModel(ZipArchive archive, Contents contents)
    {
        ZipArchiveEntry model = entriesIn(archive, "noteSkin/").FirstOrDefault(entry => hasExtension(entry, [".obj"]));

        if (model == null)
        {
            return;
        }

        byte[] data = readEntry(model);
        string text = Encoding.UTF8.GetString(data);
        string[] lines = text.Split('\n');

        if (
            !lines.Any(line => line.StartsWith("v ", StringComparison.Ordinal)) || !lines.Any(line => line.StartsWith("f ", StringComparison.Ordinal))
        )
        {
            return;
        }

        contents.NoteModel = Encoding.UTF8.GetBytes(normalizeModel(lines));

        string material = Path.ChangeExtension(model.FullName, ".mtl");
        ZipArchiveEntry materialEntry = archive.Entries.FirstOrDefault(entry => entry.FullName.Equals(material, StringComparison.OrdinalIgnoreCase));
        contents.NoteMaterial =
            materialEntry != null ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(readEntry(materialEntry)).ReplaceLineEndings("\n")) : null;
    }

    /// <summary>
    /// An .obj file in the form the game's model reader takes: one line ending, faces that name their points as
    /// point/uv/normal (with empty parts where the file has none) and counted from the start of the file
    /// </summary>
    private static string normalizeModel(string[] lines)
    {
        var result = new StringBuilder();
        int points = 0;
        int uvs = 0;
        int normals = 0;

        static string index(string value, int count)
        {
            if (!int.TryParse(value, out int number))
            {
                return "";
            }

            // Negative numbers count back from the last one read so far
            return (number < 0 ? count + number + 1 : number).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        foreach (string raw in lines)
        {
            string line = raw.TrimEnd('\r');

            if (line.StartsWith("v ", StringComparison.Ordinal))
            {
                points++;
            }
            else if (line.StartsWith("vt ", StringComparison.Ordinal))
            {
                uvs++;
            }
            else if (line.StartsWith("vn ", StringComparison.Ordinal))
            {
                normals++;
            }
            else if (line.StartsWith("f ", StringComparison.Ordinal))
            {
                IEnumerable<string> corners = line[2..]
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(corner =>
                    {
                        string[] parts = corner.Split('/');
                        string uv = parts.Length > 1 ? index(parts[1], uvs) : "";
                        string normal = parts.Length > 2 ? index(parts[2], normals) : "";

                        return normal == "" ? $"{index(parts[0], points)}/{uv}" : $"{index(parts[0], points)}/{uv}/{normal}";
                    });
                line = "f " + string.Join(' ', corners);
            }

            result.Append(line).Append('\n');
        }

        return result.ToString();
    }

    /// <summary>
    /// The first sound file in <paramref name="folder"/> that really is an mp3, ogg or wav file
    /// </summary>
    private static byte[] readSound(ZipArchive archive, string folder)
    {
        foreach (ZipArchiveEntry entry in entriesIn(archive, folder).Where(entry => hasExtension(entry, sound_extensions)))
        {
            byte[] data = readEntry(entry);

            if (isSound(data))
            {
                return data;
            }
        }

        return null;
    }

    private static readonly string[] sound_extensions = [".mp3", ".ogg", ".wav"];

    /// <summary>
    /// Ogg, wav or mp3 data: an mp3 starts with its tags or straight with a frame
    /// </summary>
    private static bool isSound(byte[] data) =>
        data.Length > 12
        && (
            Encoding.ASCII.GetString(data, 0, 4) == "OggS"
            || Encoding.ASCII.GetString(data, 0, 3) == "ID3"
            || (Encoding.ASCII.GetString(data, 0, 4) == "RIFF" && Encoding.ASCII.GetString(data, 8, 4) == "WAVE")
            || (data[0] == 0xFF && (data[1] & 0xE0) == 0xE0)
        );

    private static Image readImage(ZipArchive archive, string folder)
    {
        // Only image files: a video background is large and cannot be shown anyway
        foreach (ZipArchiveEntry entry in entriesIn(archive, folder).Where(entry => hasExtension(entry, image_extensions)))
        {
            byte[] data = readEntry(entry);
            Image image = ImageTooLarge(data) ? null : util.Misc.LoadImageFromBuffer(data);

            if (image != null && !ImageTooLarge(image))
            {
                return image;
            }
        }

        return null;
    }

    /// <summary>
    /// Largest width or height of an image the game decodes: a small compressed file can claim a size that takes
    /// gigabytes once decoded
    /// </summary>
    public const int MAX_IMAGE_SIDE = 8192;

    /// <summary>
    /// Whether the header of PNG, JPEG, BMP or WebP <paramref name="data"/> gives a size over <see cref="MAX_IMAGE_SIDE"/>.
    /// Other formats pass; check the decoded image as well.
    /// </summary>
    public static bool ImageTooLarge(byte[] data) =>
        imageSize(data) is (long width, long height) && (width > MAX_IMAGE_SIDE || height > MAX_IMAGE_SIDE);

    public static bool ImageTooLarge(Image image) => image.GetWidth() > MAX_IMAGE_SIDE || image.GetHeight() > MAX_IMAGE_SIDE;

    private static (long Width, long Height)? imageSize(byte[] data)
    {
        if (data == null || data.Length < 30)
        {
            return null;
        }

        uint be16(int at) => (uint)((data[at] << 8) | data[at + 1]);
        uint be32(int at) => (be16(at) << 16) | be16(at + 2);
        uint le16(int at) => (uint)(data[at] | (data[at + 1] << 8));
        uint le24(int at) => le16(at) | ((uint)data[at + 2] << 16);

        // PNG: IHDR is the first chunk
        if (data[0] == 137 && data[1] == 80 && data[2] == 78 && data[3] == 71)
        {
            return (be32(16), be32(20));
        }

        // BMP: a negative height means top-down rows; old OS/2 headers have 16-bit sizes
        if (data[0] == 0x42 && data[1] == 0x4D)
        {
            return le16(14) == 12
                ? ((long)le16(18), (long)le16(20))
                : (Math.Abs((long)BitConverter.ToInt32(data, 18)), Math.Abs((long)BitConverter.ToInt32(data, 22)));
        }

        if (Encoding.ASCII.GetString(data, 0, 4) == "RIFF" && Encoding.ASCII.GetString(data, 8, 4) == "WEBP")
        {
            switch (Encoding.ASCII.GetString(data, 12, 4))
            {
                case "VP8 ":
                    return (le16(26) & 0x3FFF, le16(28) & 0x3FFF);
                case "VP8L":
                    uint bits = le16(21) | (le16(23) << 16);
                    return ((bits & 0x3FFF) + 1, ((bits >> 14) & 0x3FFF) + 1);
                case "VP8X":
                    return (le24(24) + 1, le24(27) + 1);
            }

            return null;
        }

        // JPEG: the size is in the start-of-frame segment
        if (data[0] == 0xFF && data[1] == 0xD8)
        {
            int at = 2;

            while (at + 9 < data.Length)
            {
                if (data[at] != 0xFF)
                {
                    return null;
                }

                byte marker = data[at + 1];

                if (marker == 0xFF)
                {
                    at++;
                    continue;
                }

                if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                {
                    return (be16(at + 7), be16(at + 5));
                }

                // Markers without a length
                if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD9))
                {
                    at += 2;
                    continue;
                }

                at += 2 + (int)be16(at + 2);
            }
        }

        return null;
    }

    private static byte[] readEntry(ZipArchiveEntry entry, long maxBytes = max_entry_bytes)
    {
        if (entry.Length > maxBytes)
        {
            throw new InvalidDataException($"{entry.FullName} is too large");
        }

        using Stream stream = entry.Open();
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;

        // The size in the zip header can lie, so the limit is also checked while unpacking
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new InvalidDataException($"{entry.FullName} is too large");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
