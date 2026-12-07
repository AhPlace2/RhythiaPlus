using System.Collections.Generic;
using Godot;

[GlobalClass]
public partial class SkinProfile : RefCounted
{
    public SkinConfig Config { get; set; } = new();

    public ImageTexture CursorImage { get; set; } = new();

    /// <summary>
    /// Optional game/cursor_trail.png, falls back to the cursor image
    /// </summary>
    public ImageTexture CursorTrailImage { get; set; } = new();

    /// <summary>
    /// Image shown behind gameplay, or null when the skin has none
    /// </summary>
    public ImageTexture BackgroundImage { get; set; }

    /// <summary>
    /// Path of the skin's background video, or null
    /// </summary>
    public string BackgroundVideo { get; set; }

    /// <summary>
    /// The background shown behind gameplay, bottom first, each picture with its place (see
    /// <see cref="SkinStyle.Backgrounds"/>); the video's texture is null. Empty when the skin has no background.
    /// </summary>
    public List<(BackgroundLayer Layer, ImageTexture Texture)> BackgroundLayers { get; set; } = [];

    /// <summary>
    /// Font for the in-game HUD text, or null for the game's own fonts
    /// </summary>
    public FontFile HudFont { get; set; }

    /// <summary>
    /// How the skin changes the HUD beyond its images
    /// </summary>
    public SkinStyle Style { get; set; } = new();

    public ImageTexture GridImage { get; set; } = new();

    public ImageTexture GridGuidesImage { get; set; } = new();

    public ImageTexture VisibilityAssistImage { get; set; } = new();

    public ImageTexture PanelLeftBackgroundImage { get; set; } = new();

    public ImageTexture PanelRightBackgroundImage { get; set; } = new();

    public ImageTexture HealthImage { get; set; } = new();

    public ImageTexture HealthBackgroundImage { get; set; } = new();

    public ImageTexture ProgressImage { get; set; } = new();

    public ImageTexture ProgressBackgroundImage { get; set; } = new();

    public ImageTexture HitsImage { get; set; } = new();

    public ImageTexture MissesImage { get; set; } = new();

    public ImageTexture MissFeedbackImage { get; set; } = new();

    public ImageTexture SettingsButtonImage { get; set; } = new();

    public ImageTexture OpenFolderButtonImage { get; set; } = new();

    public ImageTexture ImportButtonImage { get; set; } = new();

    public ImageTexture RandomButtonImage { get; set; } = new();

    public ImageTexture FilterButtonImage { get; set; } = new();

    public ImageTexture SortButtonImage { get; set; } = new();

    public ImageTexture SortAscendButtonImage { get; set; } = new();

    public ImageTexture AuthorButtonImage { get; set; } = new();

    public ImageTexture SearchButtonImage { get; set; } = new();

    public ImageTexture LayoutListButtonImage { get; set; } = new();

    public ImageTexture LayoutGridButtonImage { get; set; } = new();

    public ImageTexture SpeedPresetMinusMinusButtonImage { get; set; } = new();

    public ImageTexture SpeedPresetMinusButtonImage { get; set; } = new();

    public ImageTexture SpeedPresetMiddleButtonImage { get; set; } = new();

    public ImageTexture SpeedPresetPlusButtonImage { get; set; } = new();

    public ImageTexture SpeedPresetPlusPlusButtonImage { get; set; } = new();

    public ImageTexture PlayButtonImage { get; set; } = new();

    public ImageTexture FavoriteButtonImage { get; set; } = new();

    public ImageTexture UnfavoriteButtonImage { get; set; } = new();

    public ImageTexture CopyButtonImage { get; set; } = new();

    public ImageTexture DeleteButtonImage { get; set; } = new();

    public ImageTexture AddVideoButtonImage { get; set; } = new();

    public ImageTexture RemoveVideoButtonImage { get; set; } = new();

    public ImageTexture GrabberNormalImage { get; set; } = new();

    public ImageTexture GrabberPressedImage { get; set; } = new();

    public ImageTexture GrabberTickImage { get; set; } = new();

    public ImageTexture JukeboxPlayImage { get; set; } = new();

    public ImageTexture JukeboxPauseImage { get; set; } = new();

    public ImageTexture JukeboxSkipImage { get; set; } = new();

    public ImageTexture FavoriteImage { get; set; } = new();

    public ImageTexture MapListMaskImage { get; set; } = new();

    public ImageTexture MapListSelectionCursorImage { get; set; } = new();

    public ImageTexture MapListScrollBarTopImage { get; set; } = new();

    public ImageTexture MapListScrollBarMiddleImage { get; set; } = new();

    public ImageTexture MapListScrollBarBottomImage { get; set; } = new();

    public ImageTexture MapListScrollBarBackgroundTopImage { get; set; } = new();

    public ImageTexture MapListScrollBarBackgroundMiddleImage { get; set; } = new();

    public ImageTexture MapListScrollBarBackgroundBottomImage { get; set; } = new();

    public ImageTexture MapListGridCoverBackgroundImage { get; set; } = new();

    public ImageTexture MapInfoCoverBackgroundImage { get; set; } = new();

    public ImageTexture ModNoFailImage { get; set; } = new();

    public ImageTexture ModAutoplayImage { get; set; } = new();

    public ImageTexture ModGhostImage { get; set; } = new();

    public ImageTexture ModStrobeImage { get; set; } = new();

    public ImageTexture ModFlickerImage { get; set; } = new();

    public ImageTexture ModFlashlightImage { get; set; } = new();

    public ImageTexture ModSuddenDeathImage { get; set; } = new();
    public ImageTexture ModPerfectionImage { get; set; } = new();
    public ImageTexture ModReverseImage { get; set; } = new();
    public ImageTexture ModSpinNotesImage { get; set; } = new();
    public ImageTexture ModClickImage { get; set; } = new();

    public ImageTexture ModChaosImage { get; set; } = new();

    public ImageTexture ModVortexImage { get; set; } = new();

    public ImageTexture ModEarthquakeImage { get; set; } = new();

    public ImageTexture ModHFlipImage { get; set; } = new();

    public ImageTexture ModVFlipImage { get; set; } = new();

    public ImageTexture ModHardrockImage { get; set; } = new();

    public ImageTexture BackgroundTileImage { get; set; } = new();

    public Shader BackgroundTileShader { get; set; } = new();

    public Shader MapButtonCoverShader { get; set; } = new();

    public byte[] HitSoundBuffer { get; set; } = [];

    public byte[] MissSoundBuffer { get; set; } = [];

    public byte[] FailSoundBuffer { get; set; } = [];

    public byte[] MenuMusicBuffer { get; set; } = [];

    public static readonly Color[] DEFAULT_NOTE_COLORS = [new("ff0059"), new("ffd8e6")];

    public Color[] NoteColors { get; set; } = [.. DEFAULT_NOTE_COLORS];

    public ArrayMesh NoteMesh { get; set; } = new();

    public BaseSpace MenuSpace { get; set; }

    public BaseSpace GameSpace { get; set; }
}
