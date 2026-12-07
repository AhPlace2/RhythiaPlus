using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Tomlyn;
using util;

[GlobalClass]
public partial class SkinManager : Node
{
    public static SkinManager Instance { get; private set; }

    [Signal]
    public delegate void SavedEventHandler();

    [Signal]
    public delegate void LoadedEventHandler(SkinProfile skin);

    /// <summary>
    /// Optional note image in a skin folder; when present it replaces the note mesh
    /// </summary>
    public const string NOTE_IMAGE = "game/note.png";

    /// <summary>
    /// A note model in the skin, as made in the Note Builder of Steam Rhythia, used for notes in place of the note
    /// mesh setting's choice when that is "skin"
    /// </summary>
    public const string NOTE_MODEL = "game/note.obj";

    /// <summary>
    /// Optional image in a skin folder shown behind gameplay
    /// </summary>
    public const string BACKGROUND_IMAGE = "game/background.png";

    /// <summary>
    /// Optional video in a skin folder shown behind gameplay, without its extension: see <see cref="VIDEO_EXTENSIONS"/>
    /// </summary>
    public const string BACKGROUND_VIDEO = "game/background_video";

    /// <summary>
    /// Folder in a skin with the pictures of a background made of layers: see <see cref="SkinStyle.Backgrounds"/>
    /// </summary>
    public const string BACKGROUND_FOLDER = "game/backgrounds";

    public static readonly string[] VIDEO_EXTENSIONS = [".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm"];

    /// <summary>
    /// Optional font in a skin folder for the in-game HUD, without its extension (.ttf or .otf)
    /// </summary>
    public const string FONT_FILE = "game/font";

    /// <summary>
    /// HUD style of a skin: see <see cref="SkinStyle"/>
    /// </summary>
    public const string STYLE_FILE = "game/style.json";

    public SkinProfile Skin { get; set; } = new SkinProfile();

    public override void _Ready()
    {
        Instance = this;
    }

    public static void Save()
    {
        var settings = SettingsManager.Instance.Settings;
        var skin = Instance.Skin;

        string folder = $"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}";

        // The skin's folder can be deleted or renamed while the game runs
        if (!Directory.Exists(folder))
        {
            Logger.Log($"Skipped saving skin {settings.Skin.Value}: its folder is gone");
            return;
        }

        // The game never changes a skin's config, so one that exists stays as its author wrote it, typos and comments included
        if (!File.Exists($"{folder}/config.toml") && Toml.TryFromModel(skin.Config, out string toml, out _))
        {
            File.WriteAllText($"{folder}/config.toml", toml);
        }

        Logger.Log($"Saved skin {settings.Skin.Value}");

        Instance.EmitSignal(SignalName.Saved);
    }

    public static void Load()
    {
        var settings = SettingsManager.Instance.Settings;
        var skin = Instance.Skin;

        // Config

        skin.Config = new();

        string configFile = $"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/config.toml";

        if (File.Exists(configFile) && Toml.TryToModel(File.ReadAllText(configFile), out SkinConfig config, out _))
        {
            skin.Config = config;
        }
        else if (
            !File.Exists(configFile)
            && Directory.Exists($"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}")
            && Toml.TryFromModel(skin.Config, out string toml, out _)
        )
        {
            // Only create a missing config: overwriting one that failed to parse would wipe the user's
            // choices over a single typo, and the skin folder may not exist mid profile switch
            File.WriteAllText(configFile, toml);
        }

        // Textures

        skin.CursorImage = loadTexture("game/cursor.png");
        skin.CursorTrailImage = loadTexture("game/cursor_trail.png") ?? skin.CursorImage;
        skin.GridImage = loadTexture("game/grid.png");
        skin.BackgroundVideo = VIDEO_EXTENSIONS
            .Select(extension => $"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/{BACKGROUND_VIDEO}{extension}")
            .FirstOrDefault(File.Exists);
        skin.HudFont = loadFont($"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/{FONT_FILE}");
        skin.Style = SkinStyle.Load($"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/{STYLE_FILE}");
        skin.BackgroundImage = File.Exists($"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/{BACKGROUND_IMAGE}")
            ? loadTexture(BACKGROUND_IMAGE)
            : null;
        skin.BackgroundLayers = loadBackgroundLayers(skin);
        skin.GridGuidesImage = loadTexture("game/grid_guides.png");
        skin.VisibilityAssistImage = loadTexture("game/visibility_assist.png");
        skin.PanelLeftBackgroundImage = loadTexture("game/panel_left_background.png");
        skin.PanelRightBackgroundImage = loadTexture("game/panel_right_background.png");
        skin.HealthImage = loadTexture("game/health.png");
        skin.HealthBackgroundImage = loadTexture("game/health_background.png");
        skin.ProgressImage = loadTexture("game/progress.png");
        skin.ProgressBackgroundImage = loadTexture("game/progress_background.png");
        skin.HitsImage = loadTexture("game/hits.png");
        skin.MissesImage = loadTexture("game/misses.png");
        skin.MissFeedbackImage = loadTexture("game/miss_feedback.png");

        skin.SettingsButtonImage = loadTexture("ui/buttons/settings.png");
        skin.OpenFolderButtonImage = loadTexture("ui/buttons/open_folder.png");
        skin.ImportButtonImage = loadTexture("ui/buttons/import.png");
        skin.RandomButtonImage = loadTexture("ui/buttons/random.png");
        skin.FilterButtonImage = loadTexture("ui/buttons/filter.png");
        skin.SortButtonImage = loadTexture("ui/buttons/sort.png");
        skin.SortAscendButtonImage = loadTexture("ui/buttons/sort_ascend.png");
        skin.AuthorButtonImage = loadTexture("ui/buttons/author.png");
        skin.SearchButtonImage = loadTexture("ui/buttons/search.png");
        skin.LayoutListButtonImage = loadTexture("ui/buttons/layout_list.png");
        skin.LayoutGridButtonImage = loadTexture("ui/buttons/layout_grid.png");

        skin.SpeedPresetMinusMinusButtonImage = loadTexture("ui/buttons/speed_minus_minus.png");
        skin.SpeedPresetMinusButtonImage = loadTexture("ui/buttons/speed_minus.png");
        skin.SpeedPresetMiddleButtonImage = loadTexture("ui/buttons/speed_middle.png");
        skin.SpeedPresetPlusButtonImage = loadTexture("ui/buttons/speed_plus.png");
        skin.SpeedPresetPlusPlusButtonImage = loadTexture("ui/buttons/speed_plus_plus.png");

        skin.PlayButtonImage = loadTexture("ui/buttons/play.png");
        skin.FavoriteButtonImage = loadTexture("ui/buttons/favorite.png");
        skin.UnfavoriteButtonImage = loadTexture("ui/buttons/unfavorite.png");
        skin.CopyButtonImage = loadTexture("ui/buttons/copy.png");
        skin.DeleteButtonImage = loadTexture("ui/buttons/delete.png");
        skin.AddVideoButtonImage = loadTexture("ui/buttons/add_video.png");
        skin.RemoveVideoButtonImage = loadTexture("ui/buttons/remove_video.png");

        skin.GrabberNormalImage = loadTexture("ui/buttons/grabber_normal.png");
        skin.GrabberPressedImage = loadTexture("ui/buttons/grabber_pressed.png");
        skin.GrabberTickImage = loadTexture("ui/buttons/grabber_tick.png");

        skin.JukeboxPlayImage = loadTexture("ui/jukebox_play.png");
        skin.JukeboxPauseImage = loadTexture("ui/jukebox_pause.png");
        skin.JukeboxSkipImage = loadTexture("ui/jukebox_skip.png");
        skin.BackgroundTileImage = loadTexture("ui/background_tile.png");

        skin.FavoriteImage = loadTexture("ui/play/favorite.png");
        skin.MapListMaskImage = loadTexture("ui/play/maplist_mask.png");
        skin.MapListSelectionCursorImage = loadTexture("ui/play/maplist_selection_cursor.png");
        skin.MapListScrollBarTopImage = loadTexture("ui/play/scrollbar_top.png");
        skin.MapListScrollBarMiddleImage = loadTexture("ui/play/scrollbar_middle.png");
        skin.MapListScrollBarBottomImage = loadTexture("ui/play/scrollbar_bottom.png");
        skin.MapListScrollBarBackgroundTopImage = loadTexture("ui/play/scrollbar_background_top.png");
        skin.MapListScrollBarBackgroundMiddleImage = loadTexture("ui/play/scrollbar_background_middle.png");
        skin.MapListScrollBarBackgroundBottomImage = loadTexture("ui/play/scrollbar_background_bottom.png");
        skin.MapListGridCoverBackgroundImage = loadTexture("ui/play/grid_cover_background.png");

        skin.MapInfoCoverBackgroundImage = loadTexture("ui/play/mapinfo_cover_background.png");

        skin.ModNoFailImage = loadTexture("modifiers/nofail.png");
        skin.ModAutoplayImage = loadTexture("modifiers/autoplay.png");
        skin.ModGhostImage = loadTexture("modifiers/ghost.png");
        skin.ModStrobeImage = loadTexture("modifiers/strobe.png");
        skin.ModFlickerImage = loadTexture("modifiers/flicker.png");
        skin.ModFlashlightImage = loadTexture("modifiers/flashlight.png");
        skin.ModChaosImage = loadTexture("modifiers/chaos.png");
        skin.ModSuddenDeathImage = loadTexture("modifiers/sudden_death.png");
        skin.ModPerfectionImage = loadTexture("modifiers/perfection.png");
        skin.ModReverseImage = loadTexture("modifiers/reverse.png");
        skin.ModSpinNotesImage = loadTexture("modifiers/spin_notes.png");
        skin.ModClickImage = loadTexture("modifiers/click.png");
        skin.ModVortexImage = loadTexture("modifiers/vortex.png");
        skin.ModEarthquakeImage = loadTexture("modifiers/earthquake.png");
        skin.ModHFlipImage = loadTexture("modifiers/hflip.png");
        skin.ModVFlipImage = loadTexture("modifiers/vflip.png");
        skin.ModHardrockImage = loadTexture("modifiers/hardrock.png");

        // Shaders

        skin.BackgroundTileShader = loadShader("ui/background_tile.gdshader");
        skin.MapButtonCoverShader = loadShader("ui/play/map_button_cover.gdshader");

        // Sounds

        skin.HitSoundBuffer = loadCustomSound(CustomSounds.HIT) ?? loadSound("hit.mp3");
        skin.MissSoundBuffer = loadCustomSound(CustomSounds.MISS) ?? loadSound("miss.mp3");
        skin.FailSoundBuffer = loadSound("fail.mp3");
        skin.MenuMusicBuffer = loadSound("menu.mp3");

        // Meshes

        // A note model in the skin is used as it is; a note image, like the note skins of Steam Rhythia, is drawn on a
        // flat square instead of the mesh
        string skinFolder = $"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}";
        string noteModel = settings.NoteMesh == "skin" && File.Exists($"{skinFolder}/{NOTE_MODEL}") ? $"{skinFolder}/{NOTE_MODEL}" : null;
        ImageTexture noteImage =
            noteModel == null && settings.NoteMesh == "skin" && File.Exists($"{skinFolder}/{NOTE_IMAGE}") ? loadTexture(NOTE_IMAGE) : null;

        skin.NoteMesh =
            noteImage != null ? imageMesh(noteImage)
            : noteModel != null ? loadMesh(noteModel)
            : loadMesh($"{Constants.USER_FOLDER}/meshes/{(settings.NoteMesh == "skin" ? skin.Config.NoteMesh : settings.NoteMesh)}.obj");

        // Colors

        string colorsetPath =
            $"{Constants.USER_FOLDER}/colorsets/{(settings.NoteColors == "skin" ? skin.Config.NoteColors : settings.NoteColors)}.txt";

        // A missing or empty colorset gets the default colors rather than keeping the previous skin's
        List<Color> colors = File.Exists(colorsetPath) ? RhsSkin.ParseColors(File.ReadAllText(colorsetPath)) : [];
        skin.NoteColors = colors.Count > 0 ? [.. colors] : [.. SkinProfile.DEFAULT_NOTE_COLORS];

        // Spaces

        CustomFonts.Apply();

        // Unused ones from the previous load; a space in use is freed by SceneManager once it is removed
        util.Misc.FreeDetached([skin.GameSpace, skin.MenuSpace]);

        skin.GameSpace = loadSpace(settings.GameSpace == "skin" ? skin.Config.GameSpace : settings.GameSpace);
        skin.MenuSpace = loadSpace(
            settings.MenuSpace.Value switch
            {
                "skin" => skin.Config.MenuSpace,
                "random" => randomSpace(),
                _ => settings.MenuSpace,
            }
        );

        /////

        if (!SettingsManager.HideNotifications && !settings.HideNotifications.Value)
        {
            ToastNotification.Notify(I18n.Tr("Loaded skin [{0}]", settings.Skin.Value), autoTraslate: false);
        }

        Logger.Log($"Loaded skin {settings.Skin.Value}");

        Instance.EmitSignal(SignalName.Loaded, skin);
    }

    public static void Reload()
    {
        Save();
        Load();
    }

    /// <summary>
    /// The skin's background layers; a skin without them shows its background picture, or else its video, filling the
    /// screen
    /// </summary>
    private static List<(BackgroundLayer, ImageTexture)> loadBackgroundLayers(SkinProfile skin)
    {
        if (skin.Style.Backgrounds.Count == 0)
        {
            if (skin.BackgroundImage != null)
            {
                return [(new BackgroundLayer { File = BACKGROUND_IMAGE }, skin.BackgroundImage)];
            }

            return skin.BackgroundVideo != null ? [(new BackgroundLayer { File = BackgroundLayer.VIDEO }, null)] : [];
        }

        List<(BackgroundLayer, ImageTexture)> layers = [];
        string folder = $"{Constants.USER_FOLDER}/skins/{SettingsManager.Instance.Settings.Skin.Value}";

        foreach (BackgroundLayer layer in skin.Style.Backgrounds)
        {
            if (layer.File == BackgroundLayer.VIDEO)
            {
                if (skin.BackgroundVideo != null)
                {
                    layers.Add((layer, null));
                }
            }
            else if (layer.File != null && !layer.File.Contains("..", StringComparison.Ordinal) && File.Exists($"{folder}/{layer.File}"))
            {
                ImageTexture texture = loadTexture(layer.File);

                if (texture != null)
                {
                    layers.Add((layer, texture));
                }
            }
        }

        return layers;
    }

    private static ImageTexture loadTexture(string skinPath)
    {
        var settings = SettingsManager.Instance.Settings;
        string fullPath = $"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/{skinPath}";

        if (!File.Exists(fullPath))
        {
            string fallbackPath = $"{Constants.USER_FOLDER}/skins/default/{skinPath}";
            if (!File.Exists(fallbackPath))
            {
                return null;
            }

            fullPath = fallbackPath;
        }

        if (RhsSkin.ImageTooLarge(File.ReadAllBytes(fullPath)))
        {
            Logger.Log($"Skipped skin image {skinPath}: larger than {RhsSkin.MAX_IMAGE_SIDE} pixels");
            return null;
        }

        var image = Image.LoadFromFile(fullPath);
        if (image == null || RhsSkin.ImageTooLarge(image))
            return null;

        image.Convert(Image.Format.Rgba8);
        image.GenerateMipmaps();

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// A sound the player picked in game, which wins over the skin's sound
    /// </summary>
    private static byte[] loadCustomSound(string name)
    {
        string path = CustomSounds.PathFor(name);
        return path == null ? null : File.ReadAllBytes(path);
    }

    private static byte[] loadSound(string skinPath)
    {
        var settings = SettingsManager.Instance.Settings;
        string path = $"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/{skinPath}";
        byte[] buffer = [];

        if (File.Exists(path))
        {
            Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            buffer = file.GetBuffer((long)file.GetLength());
            file.Close();
        }

        return buffer;
    }

    private static Shader loadShader(string skinPath)
    {
        var settings = SettingsManager.Instance.Settings;
        string fullPath = $"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/{skinPath}";

        if (!File.Exists(fullPath))
        {
            fullPath = $"{Constants.USER_FOLDER}/skins/default/{skinPath}";
        }

        return File.Exists(fullPath) ? new() { Code = File.ReadAllText(fullPath) } : new();
    }

    private static ArrayMesh loadMesh(string path)
    {
        string mtlPath = path.TrimSuffix(".obj") + ".mtl";

        ArrayMesh mesh = resourceExists(path)
            ? util.Misc.OBJParser.Call("load_obj", path, resourceExists(mtlPath) ? mtlPath : null).As<ArrayMesh>()
            : null;

        // A file the parser could not make a mesh of gets the game's note
        return mesh != null && mesh.GetSurfaceCount() > 0 ? mesh : GD.Load<ArrayMesh>("res://user/meshes/squircle.obj");
    }

    private static FontFile loadFont(string pathWithoutExtension)
    {
        foreach (string extension in new[] { ".ttf", ".otf" })
        {
            if (!File.Exists(pathWithoutExtension + extension))
            {
                continue;
            }

            var font = new FontFile();

            if (font.LoadDynamicFont(pathWithoutExtension + extension) == Error.Ok)
            {
                return font;
            }
        }

        return null;
    }

    /// <summary>
    /// A square the size of the default note, showing <paramref name="texture"/> tinted by the note color
    /// </summary>
    private static ArrayMesh imageMesh(Texture2D texture)
    {
        var quad = new QuadMesh { Size = new Vector2(2, 2) };
        var mesh = new ArrayMesh();

        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, quad.GetMeshArrays());
        mesh.SurfaceSetMaterial(
            0,
            new StandardMaterial3D
            {
                AlbedoTexture = texture,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            }
        );

        return mesh;
    }

    /// <summary>
    /// A new copy of the space the game shows with <paramref name="skin"/>, and the name of that space
    /// </summary>
    public static BaseSpace NewGameSpace(SkinProfile skin, out string name)
    {
        var settings = SettingsManager.Instance.Settings;
        name = settings.GameSpace == "skin" ? skin.Config.GameSpace : settings.GameSpace;

        return loadSpace(name);
    }

    /// <summary>
    /// One of the spaces that can be picked for the menu, except the empty ones
    /// </summary>
    private static string randomSpace()
    {
        string[] spaces = [.. SettingsManager.Instance.Settings.MenuSpace.List.Values.Except(["skin", "random", "void", "solid"])];

        return spaces[Random.Shared.Next(spaces.Length)];
    }

    private const string default_space = "res://prefabs/spaces/void.tscn";

    /// <summary>
    /// A new copy of the space named <paramref name="name"/>, which comes from a skin's config or a profile, so only a
    /// plain name of one of the game's spaces is used; anything else gets the default space
    /// </summary>
    private static BaseSpace loadSpace(string name)
    {
        string path = $"res://prefabs/spaces/{name}.tscn";
        bool valid = !string.IsNullOrEmpty(name) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-') && resourceExists(path);

        if (valid && GD.Load<PackedScene>(path)?.Instantiate() is Node node)
        {
            if (node is BaseSpace space)
            {
                return space;
            }

            node.Free();
        }

        return GD.Load<PackedScene>(default_space).Instantiate<BaseSpace>();
    }

    private static bool resourceExists(string path)
    {
        return ResourceLoader.Exists(path) || Godot.FileAccess.FileExists(path);
    }
}
