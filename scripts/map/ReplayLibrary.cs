using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Godot;
using util;

/// <summary>
/// The saved replay files: which runs to keep, the list of them, and sharing them with others
/// </summary>
public static class ReplayLibrary
{
    public const string EXTENSION = "phxr";

    /// <summary>
    /// Values of the setting for which replays to keep
    /// </summary>
    public const string KEEP_ALL = "all runs";
    public const string KEEP_PASSES = "passes";
    public const string KEEP_BESTS = "personal bests";
    public const string KEEP_NONE = "only when I save";

    private const string imported_mark = "_imported_";
    private const long max_file_size = 64 * 1024 * 1024;
    private const int hash_length = 32;
    private const int frame_length = 12;

    /// <summary>
    /// Called on the main thread when replays were added or removed
    /// </summary>
    public static event Action Changed;

    public static string Folder => $"{Constants.USER_FOLDER}/replays";

    /// <summary>
    /// Holds the replay of the last run while it is recorded, and after it if the settings say not to keep it. It can still
    /// be watched and saved until the next run starts.
    /// </summary>
    public static string UnsavedFolder => $"{Folder}/unsaved";

    public static string ExportFolder => $"{Constants.USER_FOLDER}/export";

    /// <summary>
    /// What a replay file says about its run, without the cursor's movement
    /// </summary>
    public sealed record Entry
    {
        public string Path { get; init; }
        public string MapID { get; init; }
        public double Speed { get; init; }
        public double StartFrom { get; init; }
        public bool Passed { get; init; }
        public bool Failed { get; init; }
        public string[] Modifiers { get; init; }
        public int Hits { get; init; }
        public int Misses { get; init; }

        /// <summary>
        /// Notes of the whole map
        /// </summary>
        public int NoteCount { get; init; }

        /// <summary>
        /// The score, counted again from the hits and misses
        /// </summary>
        public ulong Score { get; init; }

        /// <summary>
        /// Where the run ended, in milliseconds
        /// </summary>
        public double End { get; init; }
        public DateTime Time { get; init; }

        public string ID => System.IO.Path.GetFileNameWithoutExtension(Path);
        public bool Imported => IsImported(ID);
        public double Accuracy => Hits + Misses == 0 ? 0 : 100.0 * Hits / (Hits + Misses);

        /// <summary>
        /// The map in the library, null if it isn't installed
        /// </summary>
        public Map Map => MapManager.GetMapByFolder(MapID);
        public string Title => Map?.PrettyTitle ?? MapID;
    }

    public static bool IsReplay(string path) => Path.GetExtension(path).Equals($".{EXTENSION}", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the replay with this id came from someone else
    /// </summary>
    public static bool IsImported(string id) => id?.Contains(imported_mark, StringComparison.Ordinal) == true;

    /// <summary>
    /// The file of a run's replay, saved or not. It may not exist.
    /// </summary>
    public static string PathOf(string id)
    {
        string unsaved = $"{UnsavedFolder}/{id}.{EXTENSION}";

        return File.Exists(unsaved) ? unsaved : $"{Folder}/{id}.{EXTENSION}";
    }

    public static bool IsUnsaved(string path) =>
        Path.GetFileName(Path.GetDirectoryName(path)) == Path.GetFileName(UnsavedFolder) && File.Exists(path);

    /// <summary>
    /// Makes room for the replay of a new run and returns the file to record it to
    /// </summary>
    public static string NewFile(string id)
    {
        Directory.CreateDirectory(UnsavedFolder);

        foreach (string file in Directory.GetFiles(UnsavedFolder, $"*.{EXTENSION}"))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
            }
        }

        return $"{UnsavedFolder}/{id}.{EXTENSION}";
    }

    /// <summary>
    /// Whether the settings say to keep the replay of a run that just ended. Has to be asked before its score is saved.
    /// </summary>
    public static bool ShouldKeep(Attempt attempt)
    {
        bool passed = attempt.Alive && attempt.Qualifies;

        return SettingsManager.Instance.Settings.KeepReplays.Value switch
        {
            KEEP_PASSES => passed,
            KEEP_BESTS => passed && attempt.StartFrom == 0 && isBest(attempt),
            KEEP_NONE => false,
            _ => true,
        };
    }

    private static bool isBest(Attempt attempt)
    {
        int[] noteTimes = [.. attempt.Map.Notes.Select(note => note.Millisecond)];
        Leaderboard leaderboard = Leaderboard.Load(attempt.Map.Name, noteTimes);

        return !leaderboard.Scores.Any(score => score.Qualifies && score.Value >= attempt.Score);
    }

    /// <summary>
    /// Keeps a replay that the next run would have replaced, and returns its new file
    /// </summary>
    public static string Keep(string path)
    {
        string kept = $"{Folder}/{Path.GetFileName(path)}";
        File.Move(path, kept, true);
        changed();

        return kept;
    }

    /// <summary>
    /// All saved replays, newest first. Files that can't be read are left out.
    /// </summary>
    public static List<Entry> List()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        return
        [
            .. Directory
                .GetFiles(Folder, $"*.{EXTENSION}")
                .Select(path =>
                {
                    try
                    {
                        using FileStream file = File.OpenRead(path);

                        return read(file, $"{Folder}/{Path.GetFileName(path)}");
                    }
                    catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
                    {
                        // Runs the game was closed in the middle of were never finished
                        return null;
                    }
                })
                .Where(entry => entry != null)
                .OrderByDescending(entry => entry.Time),
        ];
    }

    private static Entry read(Stream stream, string path)
    {
        using BinaryReader reader = new(stream, Encoding.UTF8, true);

        string text()
        {
            uint length = reader.ReadUInt32();
            checkLeft(stream, length);

            return Encoding.UTF8.GetString(reader.ReadBytes((int)length));
        }

        bool isReplay = Encoding.ASCII.GetString(reader.ReadBytes(4)) == EXTENSION;
        byte version = reader.ReadByte();

        if (!isReplay || version is not (1 or 2))
        {
            throw new InvalidDataException("not a replay, or from a newer version");
        }

        double speed = reader.ReadDouble();
        double startFrom = reader.ReadDouble();

        // Approach rate, distance and fade, two switches, then parallax, field of view, note size and sensitivity
        stream.Seek(3 * 8 + 2 + 4 * 8, SeekOrigin.Current);

        byte status = reader.ReadByte();
        string modifiers = text();
        string mapID = text();
        ulong noteCount = reader.ReadUInt64();
        text();
        ulong frames = reader.ReadUInt64();

        if (frames <= 1 || frames > (ulong)stream.Length / frame_length)
        {
            throw new InvalidDataException("no cursor movement");
        }

        stream.Seek((long)(frames - 1) * frame_length, SeekOrigin.Current);
        float end = reader.ReadSingle();
        stream.Seek(frame_length - 4, SeekOrigin.Current);

        ulong first = reader.ReadUInt64();
        ulong judged = reader.ReadUInt64();
        checkLeft(stream, judged);

        if (noteCount > int.MaxValue || first > noteCount || judged > noteCount - first)
        {
            throw new InvalidDataException("more hits than notes");
        }

        if (!double.IsFinite(speed) || speed <= 0 || !double.IsFinite(startFrom) || !float.IsFinite(end))
        {
            throw new InvalidDataException("impossible times");
        }

        byte[] timings = reader.ReadBytes((int)judged);
        int misses = timings.Count(timing => timing == 255);
        string[] modifierNames = modifiers.Split('_', StringSplitOptions.RemoveEmptyEntries);

        // Very old replays name the map's file instead of its folder
        if (mapID.EndsWith(".phxm", StringComparison.OrdinalIgnoreCase))
        {
            mapID = mapID[..^5];
        }

        return new()
        {
            Path = path,
            MapID = mapID,
            Speed = speed,
            StartFrom = startFrom,
            Passed = status == 0,
            Failed = status > 1,
            Modifiers = modifierNames,
            Hits = (int)judged - misses,
            Misses = misses,
            NoteCount = (int)noteCount,
            Score = score(timings, version, (int)noteCount, (int)first, speed, modifierNames),
            End = end,
            Time = File.GetLastWriteTime(path),
        };
    }

    private static ulong score(byte[] timings, byte version, int noteCount, int first, double speed, string[] modifiers)
    {
        double bonus = Rhythia
            .Modifiers.Where(mod => modifiers.Contains(mod.Name))
            .Aggregate(Scoring.SpeedBonus(speed), (bonus, mod) => bonus * mod.ScoreMultiplier);
        ScoreCounter counter = new(noteCount - first, Scoring.MultiplierIncrement(noteCount), bonus);

        foreach (byte timing in timings)
        {
            if (timing == 255)
            {
                counter.Miss();
            }
            else
            {
                counter.Hit(Scoring.Judge(timing / (version == 1 ? 4 : Scoring.REPLAY_TIMING_SCALE)));
            }
        }

        return counter.Score;
    }

    /// <summary>
    /// The other replays of the same map with its notes in the same places, so the cursor can be compared. The player's best
    /// run from the start is returned on its own, null if there is none.
    /// </summary>
    public static (Entry Best, List<Entry> Others) Comparable(Replay replay)
    {
        string mapID = replay.MapID.EndsWith(".phxm", StringComparison.OrdinalIgnoreCase) ? replay.MapID[..^5] : replay.MapID;
        HashSet<string> mapModifiers = [.. replay.Modifiers.Where(mod => mod is IMapModifier).Select(mod => mod.Name)];
        HashSet<string> allMapModifiers = [.. Rhythia.Modifiers.Where(mod => mod is IMapModifier).Select(mod => mod.Name)];

        List<Entry> others =
        [
            .. List()
                .Where(entry =>
                    entry.MapID == mapID
                    && entry.ID != replay.ID
                    && entry.NoteCount == (int)replay.MapNoteCount
                    && mapModifiers.SetEquals(entry.Modifiers.Where(allMapModifiers.Contains))
                ),
        ];
        Entry best = others
            .Where(entry => !entry.Imported && entry.StartFrom == 0)
            .OrderByDescending(entry => entry.Passed)
            .ThenByDescending(entry => entry.Score)
            .FirstOrDefault();

        return (best, [.. others.Where(entry => entry != best)]);
    }

    private static void checkLeft(Stream stream, ulong length)
    {
        if (length > (ulong)(stream.Length - stream.Position))
        {
            throw new InvalidDataException("the file ends too early");
        }
    }

    /// <summary>
    /// Copies replay files into the library and returns them. Ones that are already there are returned too, but not copied.
    /// </summary>
    public static List<Entry> Import(IEnumerable<string> files)
    {
        List<Entry> entries = [];
        int added = 0;
        int failed = 0;

        Directory.CreateDirectory(Folder);

        foreach (string file in files)
        {
            try
            {
                (Entry entry, bool isNew) = import(file);
                entries.Add(entry);
                added += isNew ? 1 : 0;
            }
            catch (Exception exception)
            {
                Logger.Error($"Could not import the replay {file}: {exception.Message}");
                failed++;
            }
        }

        if (failed > 0)
        {
            notify(I18n.TrN("{0} replay could not be read", "{0} replays could not be read", failed, failed), 2);
        }

        if (added > 0)
        {
            notify(I18n.TrN("Imported {0} replay", "Imported {0} replays", added, added), 0);
            changed();
        }
        else if (entries.Count > 0)
        {
            notify(I18n.Tr("You already have this replay"), 0);
        }

        if (entries.FirstOrDefault(entry => entry.Map == null) is Entry missing)
        {
            notify(I18n.Tr("Get the map {0} to watch this replay", missing.MapID), 1);
        }

        return entries;
    }

    private static (Entry Entry, bool IsNew) import(string file)
    {
        if (new FileInfo(file).Length is < hash_length or > max_file_size)
        {
            throw new InvalidDataException("not the size of a replay");
        }

        byte[] bytes = File.ReadAllBytes(file);
        byte[] hash = bytes[^hash_length..];

        if (!SHA256.HashData(bytes.AsSpan(0, bytes.Length - hash_length)).AsSpan().SequenceEqual(hash))
        {
            throw new InvalidDataException("invalid hash");
        }

        using MemoryStream stream = new(bytes);
        Entry entry = read(stream, file);

        // The name leads to the map's folder and the file comes from someone else
        if (entry.MapID.Trim(' ', '.') == "" || entry.MapID.IndexOfAny(['/', '\\', ':']) >= 0)
        {
            throw new InvalidDataException("invalid map name");
        }

        if (findCopy(bytes.Length, hash) is string existing)
        {
            return (entry with { Path = existing }, false);
        }

        string name = $"{fileName(entry.MapID)}{imported_mark}{Convert.ToHexString(hash)[..16].ToLowerInvariant()}";
        string path = $"{Folder}/{name}.{EXTENSION}";
        FileOperations.WriteSafely(path, bytes);
        File.SetLastWriteTime(path, entry.Time);

        return (entry with { Path = path }, true);
    }

    private static string findCopy(long length, byte[] hash)
    {
        foreach (FileInfo file in new DirectoryInfo(Folder).EnumerateFiles($"*.{EXTENSION}").Where(file => file.Length == length))
        {
            using FileStream stream = file.OpenRead();
            stream.Seek(-hash_length, SeekOrigin.End);
            byte[] other = new byte[hash_length];
            stream.ReadExactly(other);

            if (other.AsSpan().SequenceEqual(hash))
            {
                return $"{Folder}/{file.Name}";
            }
        }

        return null;
    }

    /// <summary>
    /// Copies a replay to the export folder under a readable name and returns the new file. The name in the library isn't
    /// used because it holds an id of this computer.
    /// </summary>
    public static string Export(Entry entry)
    {
        Directory.CreateDirectory(ExportFolder);

        string accuracy = entry.Accuracy.ToString("0.00", CultureInfo.InvariantCulture);
        string time = entry.Time.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
        string path = $"{ExportFolder}/{fileName(entry.Title)} {accuracy}% {time}.{EXTENSION}";
        File.Copy(entry.Path, path, true);

        return path;
    }

    /// <summary>
    /// Moves a replay to the system's trash
    /// </summary>
    public static bool Delete(Entry entry)
    {
        if (OS.MoveToTrash(Path.GetFullPath(entry.Path)) != Error.Ok)
        {
            notify(I18n.Tr("Could not delete the replay"), 2);
            return false;
        }

        changed();

        return true;
    }

    /// <summary>
    /// Starts playing replay files. Several are shown at once, as far as they are of the same map with the same speed,
    /// start and modifiers as the first.
    /// </summary>
    public static bool Watch(params string[] paths)
    {
        List<Replay> replays = [];

        foreach (string path in paths)
        {
            try
            {
                Replay replay = new(path);

                // Says itself what is wrong with it
                if (replay.Valid && (replays.Count == 0 || replay == replays[0]))
                {
                    replays.Add(replay);
                }
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
                notify(I18n.Tr("Replay file corrupted"), 2);
            }
        }

        if (replays.Count == 0)
        {
            return false;
        }

        Replay first = replays[0];
        Game.Play(new Map { FolderPath = first.MapFilePath }, first.Speed, first.StartFrom, first.CameraMode, first.Modifiers, null, [.. replays]);

        return true;
    }

    private static string fileName(string text)
    {
        // The same on every system, so a name from one works on the others
        string name = string.Concat(text.Select(letter => letter < ' ' || "<>:\"/\\|?*".Contains(letter) ? '_' : letter)).Trim(' ', '.');

        return name.Length > 80 ? name[..80].Trim(' ', '.') : name;
    }

    private static void notify(string text, int severity) => _ = ToastNotification.Notify(text, severity, autoTraslate: false);

    private static void changed() => Callable.From(() => Changed?.Invoke()).CallDeferred();
}
