using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Godot;
using SQLite;

public partial class Map : RefCounted
{
    public static Texture2D DefaultCover = GD.Load<Texture2D>("res://textures/empty.png");

    [PrimaryKey]
    [AutoIncrement]
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
    public int? CacheVersion { get; set; }
    public string LastModifiedMetadata { get; set; }
    public string LastModifiedNotes { get; set; }

    /// <summary>
    /// The hash of the metadata.json, then the objects.phxmo in order
    /// </summary>
    public string MetadataObjectHash { get; set; }

    public string Collection { get; set; } = string.Empty;

    [Ignore]
    public MapSet MapSet { get; set; }

    public string FolderPath { get; set; } = string.Empty;

    private DateTime? dateAdded;

    /// <summary>
    /// When the map was added to the library (its folder was created by an import or download)
    /// </summary>
    [Ignore]
    public DateTime DateAdded =>
        dateAdded ??= !string.IsNullOrEmpty(FolderPath) && Directory.Exists(FolderPath) ? Directory.GetCreationTime(FolderPath) : DateTime.MinValue;

    public bool Favorite { get; set; }

    [Ignore]
    public bool Ephemeral { get; set; } = false;

    public string Artist { get; set; } = string.Empty;

    public string ArtistLink { get; set; } = string.Empty;

    public string ArtistPlatform { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string PrettyTitle { get; set; } = string.Empty;

    public float Rating { get; set; } = 0;

    public string CachedMappers { get; set; } = string.Empty;

    [Ignore]
    public string[] Mappers { get; set; } = [];

    public string PrettyMappers { get; set; } = string.Empty;

    public string DifficultyName { get; set; } = string.Empty;

    /// <summary>
    /// Optional BBCode-styled variant of <see cref="DifficultyName"/>, only shown when stripping its tags yields <see cref="DifficultyName"/>
    /// </summary>
    public string PrettyDifficultyName { get; set; } = string.Empty;

    /// <summary>
    /// Set by the mapper when the map contains flashing lights or other photosensitivity triggers
    /// </summary>
    public bool EpilepsyWarning { get; set; } = false;

    /// <summary>
    /// Map contains explicit content (lyrics, imagery), can be hidden with map filters
    /// </summary>
    public bool Explicit { get; set; } = false;

    /// <summary>
    /// Per-map audio offset in milliseconds, added on top of the global local offset
    /// </summary>
    public int LocalOffset { get; set; } = 0;

    /// <summary>
    /// The player turned this map's own video off
    /// </summary>
    public bool VideoOff { get; set; } = false;

    /// <summary>
    /// Beats per minute, or 0 if nobody entered them
    /// </summary>
    public double Bpm { get; set; } = 0;

    /// <summary>
    /// Words to find the map by, separated by commas
    /// </summary>
    public string Tags { get; set; } = string.Empty;

    /// <summary>
    /// Times in milliseconds the player marked to start from, separated by commas
    /// </summary>
    public string Bookmarks { get; set; } = string.Empty;

    /// <summary>
    /// Number of notes, known without reading them
    /// </summary>
    public int NoteCount { get; set; } = 0;

    /// <summary>
    /// Where notes approach faster or slower, in order
    /// </summary>
    [Ignore]
    public MapTiming.ApproachPoint[] ApproachSpeeds { get; set; } = [];

    public int Difficulty { get; set; } = 0;

    public int Length { get; set; } = 0;

    [Ignore]
    public byte[] AudioBuffer { get; set; } = [];

    public string AudioExt { get; set; } = string.Empty;

    public int PlayCount { get; set; } = 0;

    /// <summary>
    /// The cover if it is loaded, else <see cref="DefaultCover"/>; unlike <see cref="Cover"/>, this never reads the file
    /// </summary>
    [Ignore]
    public Texture2D LoadedCover { get; private set; } = DefaultCover;

    [Ignore]
    public Texture2D Cover
    {
        get => getCover();
        set => LoadedCover = value;
    }

    [Ignore]
    public AudioStream Audio { get; set; } = null;

    [Ignore]
    public byte[] CoverBuffer { get; set; } = [];

    private byte[] videoBuffer = [];

    /// <summary>
    /// The map's video file, for a map decoded from its folder. Read only when it is needed: the game plays it from the
    /// file, and videos are large.
    /// </summary>
    [Ignore]
    public string VideoFile { get; set; } = null;

    [Ignore]
    public byte[] VideoBuffer
    {
        get => VideoFile != null ? File.ReadAllBytes(VideoFile) : videoBuffer;
        set
        {
            videoBuffer = value;
            VideoFile = null;
        }
    }

    [Ignore]
    public bool HasVideo => VideoFile != null || videoBuffer != null;

    private Note[] notes;

    [Ignore]
    public Note[] Notes
    {
        get => notes ?? TryParseNotes();
        set => notes = value;
    }

    public List<int> GetBookmarks() =>
        [
            .. (Bookmarks ?? "")
                .Split(',')
                .Select(part => int.TryParse(part, CultureInfo.InvariantCulture, out int time) ? time : -1)
                .Where(time => time >= 0)
                .Order(),
        ];

    /// <summary>
    /// Returns false if there is one within half a second already
    /// </summary>
    public bool AddBookmark(int millisecond)
    {
        List<int> times = GetBookmarks();

        if (times.Exists(time => Math.Abs(time - millisecond) < 500))
        {
            return false;
        }

        Bookmarks = string.Join(',', times.Append(millisecond).Order());

        return true;
    }

    public void RemoveBookmark(int millisecond) => Bookmarks = string.Join(',', GetBookmarks().Where(time => time != millisecond));

    public Note[] TryParseNotes()
    {
        try
        {
            notes = MapParser.DecodePHXMO($"{MapUtil.ContentFolder(this)}/objects.phxmo");
            return notes;
        }
        catch
        {
            return [];
        }
    }

    public void UnloadCover()
    {
        if (LoadedCover == DefaultCover)
        {
            return;
        }

        LoadedCover.Dispose();
        LoadedCover = DefaultCover;
    }

    /// <summary>
    /// Drops everything read from the map's files, after they were replaced
    /// </summary>
    public void ForgetContent()
    {
        UnloadCover();
        CoverColor = null;
        notes = null;
        dateAdded = null;
    }

    /// <summary>
    /// A cover picture read from disk and its average colour
    /// </summary>
    public readonly record struct LoadedImage(Texture2D Texture, Color? Color);

    [Ignore]
    public string CoverPath => $"{MapUtil.ContentFolder(this)}/cover.png";

    [Ignore]
    public bool CoverNeedsLoading => LoadedCover == DefaultCover && File.Exists(CoverPath);

    /// <summary>
    /// Average colour of the cover, known once the cover has been loaded
    /// </summary>
    [Ignore]
    public Color? CoverColor { get; private set; }

    /// <summary>
    /// Reads a cover file; can run on any thread
    /// </summary>
    public static LoadedImage ReadCover(string path)
    {
        using Image image = util.Misc.LoadImageFromBuffer(File.ReadAllBytes(path));

        return image == null ? default : new(ImageTexture.CreateFromImage(image), util.Misc.AverageColor(image));
    }

    /// <summary>
    /// Takes over a cover from <see cref="ReadCover"/>, unless another one was loaded in the meantime
    /// </summary>
    public void KeepCover(LoadedImage image)
    {
        if (image.Texture == null)
        {
            return;
        }

        if (LoadedCover != DefaultCover)
        {
            image.Texture.Dispose();
            return;
        }

        LoadedCover = image.Texture;
        CoverColor = image.Color;
    }

    /// <summary>
    /// Loads the cover on the spot, which drops frames: menus use <see cref="CoverLoader"/>
    /// </summary>
    private Texture2D getCover()
    {
        if (CoverNeedsLoading)
        {
            KeepCover(ReadCover(CoverPath));
        }

        return LoadedCover;
    }

    public Map() { }

    public Map(
        string folderPath,
        Note[] data = null,
        string id = null,
        string artist = "",
        string title = "",
        float rating = 0,
        string[] mappers = null,
        int difficulty = 0,
        string difficultyName = null,
        int? length = null,
        byte[] audioBuffer = null,
        byte[] coverBuffer = null,
        byte[] videoBuffer = null,
        bool ephemeral = false,
        string artistLink = "",
        string artistPlatform = ""
    )
    {
        CacheVersion = 2;

        FolderPath = folderPath;
        Ephemeral = ephemeral;
        MetadataObjectHash = "";
        LastModifiedMetadata = "";
        LastModifiedNotes = "";
        Artist = (artist ?? "").StripEscapes();
        ArtistLink = artistLink;
        ArtistPlatform = artistPlatform;
        Title = (title ?? "").StripEscapes();
        PrettyTitle = Artist != "" ? $"{Artist} - {Title}" : Title;
        Rating = rating;
        Mappers = mappers?.Select(util.String.SanitizeControlCharacters).ToArray() ?? ["N/A"];
        PrettyMappers = "N/A";
        CachedMappers = "N/A";
        PrettyMappers = Mappers.Join();
        CachedMappers = Mappers.Join("_");
        Difficulty = Math.Clamp(difficulty, 0, Constants.DIFFICULTIES.Length - 1);
        DifficultyName = difficultyName?.StripEscapes() ?? Constants.DIFFICULTIES[Difficulty];
        AudioBuffer = audioBuffer;
        CoverBuffer = coverBuffer;
        VideoBuffer = videoBuffer;
        Notes = data ?? [];
        NoteCount = Notes.Length;
        Length = length ?? Notes[^1].Millisecond;
        Name = NameFromPath(FolderPath);
        AudioExt = DetectAudioExt(AudioBuffer);

        MapManager.Sanitize(this);
    }

    /// <summary>
    /// File extension for an audio buffer, by its magic bytes; anything unrecognised is treated as mp3
    /// </summary>
    public static string DetectAudioExt(byte[] buffer)
    {
        if (buffer == null || buffer.Length < 4)
        {
            return "mp3";
        }

        if (Encoding.ASCII.GetString(buffer, 0, 4) == "OggS")
        {
            return "ogg";
        }

        if (buffer.Length >= 12 && Encoding.ASCII.GetString(buffer, 0, 4) == "RIFF" && Encoding.ASCII.GetString(buffer, 8, 4) == "WAVE")
        {
            return "wav";
        }

        return "mp3";
    }

    /// <summary>
    /// Map name from a map file or map folder path; folder names can contain dots (e.g. "feat. artist"), so only real map extensions are stripped
    /// </summary>
    public static string NameFromPath(string path)
    {
        string fileName = Path.GetFileName((path ?? "").TrimEnd('/', '\\'));
        string extension = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();

        return extension != "" && MapParser.IsValidExt(extension) ? Path.GetFileNameWithoutExtension(fileName) : fileName;
    }

    /// <summary>
    /// Difficulty name as BBCode for rich text labels, using <see cref="PrettyDifficultyName"/> when it matches the plain name
    /// </summary>
    public string GetDifficultyNameBBCode()
    {
        string pretty = util.String.SanitizeControlCharacters(PrettyDifficultyName);

        if (!string.IsNullOrEmpty(pretty) && util.String.StripBBCode(pretty) == DifficultyName)
        {
            return util.String.SanitizeBBCodeAllowlist(pretty);
        }

        return util.String.SanitizeBBCode(DifficultyName);
    }

    public string EncodeMeta()
    {
        string path = $"{MapUtil.MapsFolder}/{Name}";
        return Json.Stringify(
            new Godot.Collections.Dictionary()
            {
                ["ID"] = Name,
                ["Artist"] = Artist,
                ["ArtistLink"] = ArtistLink,
                ["ArtistPlatform"] = ArtistPlatform,
                ["Title"] = Title,
                ["Rating"] = Rating,
                ["Mappers"] = Mappers,
                ["Difficulty"] = Difficulty,
                ["DifficultyName"] = DifficultyName,
                ["PrettyDifficultyName"] = PrettyDifficultyName ?? "",
                ["EpilepsyWarning"] = EpilepsyWarning,
                ["Explicit"] = Explicit,
                ["Length"] = Length,
                ["Bpm"] = Bpm,
                ["Tags"] = Tags ?? "",
                ["ApproachSpeeds"] = new Godot.Collections.Array(
                    ApproachSpeeds.Select(point => (Variant)new Godot.Collections.Array { point.Millisecond, point.Speed })
                ),
                ["HasAudio"] = AudioBuffer != null && File.Exists($"{path}/audio.{AudioExt}"),
                ["HasCover"] = CoverBuffer != null && File.Exists($"{path}/cover.png"),
                ["HasVideo"] = HasVideo && File.Exists($"{path}/video.mp4"),
                ["AudioExt"] = AudioExt,
            },
            "\t"
        );
    }
}
