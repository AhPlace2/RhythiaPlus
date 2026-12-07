using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Godot;
using Godot.Collections;
using util;

public partial class MapParser : Node
{
    [Signal]
    public delegate void MapsImportStartedEventHandler();

    [Signal]
    public delegate void MapsImportFinishedEventHandler(Map[] maps);

    [Signal]
    public delegate void MapImportedEventHandler(Map map);

    public static MapParser Instance { get; private set; }

    public override void _Ready()
    {
        Instance = this;
        AddChild(new ImportProgress());
    }

    public static bool IsValidExt(string ext) => ext == "phxm" || ext == "sspm" || ext == "txt" || ext == "rhm";

    public static async Task BulkImport(string[] files, bool notify = false, bool migrateLegacyMaps = false)
    {
        if (files == null || files.Length == 0)
            return;

        if (notify)
            _ = ToastNotification.Notify(I18n.TrN("Importing {0} map", "Importing {0} maps", files.Length, files.Length), autoTraslate: false);

        await Task.Run(() =>
        {
            double start = Time.GetTicksUsec();
            int good = 0;
            int corrupted = 0;
            var maps = new ConcurrentBag<Map>();
            object destinationLock = new();

            Callable.From(() => Instance.EmitSignal(SignalName.MapsImportStarted)).CallDeferred();
            ImportProgress.Start(files.Length);
            Parallel.ForEach(
                files,
                new ParallelOptions { MaxDegreeOfParallelism = Math.Max(System.Environment.ProcessorCount / 4, 1) },
                file =>
                {
                    try
                    {
                        Map map;

                        try
                        {
                            map = Decode(file);
                        }
                        catch when (migrateLegacyMaps)
                        {
                            map = null;
                        }

                        if (map == null)
                        {
                            // A legacy file that can't be parsed would be retried (and toasted) on every launch, so set it aside
                            if (migrateLegacyMaps)
                                moveAside(file, "broken");

                            System.Threading.Interlocked.Increment(ref corrupted);
                            return;
                        }

                        if (migrateLegacyMaps)
                            migrateLegacyMap(map, file, destinationLock);
                        else
                            Encode(map);

                        maps.Add(map);
                        System.Threading.Interlocked.Increment(ref good);
                        Callable.From(() => Instance.EmitSignal(SignalName.MapImported, map)).CallDeferred();
                    }
                    catch
                    {
                        System.Threading.Interlocked.Increment(ref corrupted);
                    }
                    finally
                    {
                        ImportProgress.Step();
                    }
                }
            );
            ImportProgress.Finish();

            double duration = (Time.GetTicksUsec() - start) / 1000;
            Logger.Log($"BULK IMPORT: {duration}ms; TOTAL: {good + corrupted}; CORRUPT: {corrupted}");
            Callable.From(() => Instance.EmitSignal(SignalName.MapsImportFinished, maps.ToArray())).CallDeferred();
        });

        SoundManager.UpdateJukeboxQueue();
        if (notify)
            _ = ToastNotification.Notify(
                I18n.TrN("Finished importing {0} map", "Finished importing {0} maps", files.Length, files.Length),
                autoTraslate: false
            );
    }

    private static void migrateLegacyMap(Map map, string sourcePath, object destinationLock)
    {
        string mapsDirectory = MapUtil.MapsFolder;
        string originalName = map.Name;
        string destination = Path.Combine(mapsDirectory, originalName);

        // Maps found in nested folders keep that folder as their collection (#196)
        string relativeFolder = Path.GetRelativePath(mapsDirectory, Path.GetDirectoryName(sourcePath) ?? mapsDirectory).Replace('\\', '/');

        if (relativeFolder != "." && !relativeFolder.StartsWith("..", StringComparison.Ordinal))
        {
            map.Collection = relativeFolder;
        }

        lock (destinationLock)
        {
            for (int suffix = 2; Directory.Exists(destination) || File.Exists(destination); suffix++)
            {
                map.Name = $"{originalName}-{suffix}";
                destination = Path.Combine(mapsDirectory, map.Name);
            }

            Directory.CreateDirectory(destination);
        }

        try
        {
            if (Encode(map) < 0)
                throw new IOException($"Could not cache converted map {sourcePath}");
        }
        catch
        {
            if (Directory.Exists(destination))
                Directory.Delete(destination, recursive: true);
            throw;
        }

        try
        {
            File.Delete(sourcePath);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            // Left in place, the file would be migrated again on every launch as name-2, name-3...
            Logger.Error(exception);
            moveAside(sourcePath, "migrated");
        }
    }

    /// <summary>
    /// Renames a legacy map file so it no longer has a map extension and is skipped by later migrations; never deletes it
    /// </summary>
    private static void moveAside(string sourcePath, string suffix)
    {
        try
        {
            if (!File.Exists(sourcePath))
                return;

            string target = $"{sourcePath}.{suffix}";

            for (int i = 2; File.Exists(target) || Directory.Exists(target); i++)
                target = $"{sourcePath}.{i}.{suffix}";

            File.Move(sourcePath, target);
            Logger.Log($"Moved legacy map file {sourcePath} to {target}");
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }
    }

    public static void ExportEncode(Map map)
    {
        /*
        The reason we re-decode it is because the cut down map cache's map list does not
        have the buffers to save time and memory. So if we decode it, we can get the
        buffers without having to deal with other annoying shit

            -fog
        */
        Map decodedMap = Decode(map.FolderPath);

        string exportPath = $"{Constants.USER_FOLDER}/export/";
        string exportFilePath = Path.Combine(exportPath, $"{decodedMap.Name}.phxm");

        if (!Directory.Exists(exportPath))
            Directory.CreateDirectory(exportPath);

        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create))
        {
            var metadata = archive.CreateEntry("metadata.json", CompressionLevel.NoCompression);
            using (var writer = new StreamWriter(metadata.Open()))
                writer.Write(decodedMap.EncodeMeta());
            var objects = archive.CreateEntry("objects.phxmo", CompressionLevel.NoCompression);
            using (var objs = objects.Open())
            {
                using BinaryWriter bw = new BinaryWriter(objs);
                bw.Write((uint)12);
                bw.Write((uint)decodedMap.Notes.Length);
                foreach (var note in decodedMap.Notes)
                {
                    bool quantum = (int)note.X != note.X || (int)note.Y != note.Y || note.X < -1 || note.X > 1 || note.Y < -1 || note.Y > 1;
                    bw.Write((uint)note.Millisecond);
                    bw.Write(Convert.ToByte(quantum));
                    if (quantum)
                    {
                        bw.Write((float)note.X);
                        bw.Write((float)note.Y);
                    }
                    else
                    {
                        bw.Write((byte)(note.X + 1));
                        bw.Write((byte)(note.Y + 1));
                    }
                }
                bw.Write(0); // timing point count
                bw.Write(0); // brightness count
                bw.Write(0); // contrast count
                bw.Write(0); // saturation count
                bw.Write(0); // blur count
                bw.Write(0); // fov count
                bw.Write(0); // tint count
                bw.Write(0); // position count
                bw.Write(0); // rotation count
                bw.Write(0); // ar factor count
                bw.Write(0); // text count
            }

            void addAsset(string name, byte[] buffer)
            {
                var asset = archive.CreateEntry(name, CompressionLevel.NoCompression);
                using var stream = asset.Open();
                stream.Write(buffer, 0, buffer.Length);
            }

            if (decodedMap.AudioBuffer != null)
                addAsset($"audio.{decodedMap.AudioExt}", decodedMap.AudioBuffer);
            if (decodedMap.CoverBuffer != null)
                addAsset($"cover.png", decodedMap.CoverBuffer);
            if (decodedMap.HasVideo)
                addAsset($"video.mp4", decodedMap.VideoBuffer);
        }

        File.WriteAllBytes(exportFilePath, ms.ToArray());
    }

    public static int Encode(Map map, bool logBenchmark = false)
    {
        double start = Time.GetTicksUsec();

        string mapDirectory = $"{Constants.USER_FOLDER}/maps";
        string mapFolderPath = MapUtil.FolderFor(map.Name) ?? throw new InvalidDataException($"\"{map.Name}\" can't be used as a map name");
        map.Name = Path.GetFileName(mapFolderPath);
        // string mapFilePath = Path.Combine(mapDirectory, $"{map.Name}.{Constants.DEFAULT_MAP_EXT}");

        if (!Directory.Exists(mapDirectory))
            Directory.CreateDirectory(mapDirectory);
        if (!Directory.Exists(mapFolderPath))
            Directory.CreateDirectory(mapFolderPath);

        // Re-encoding over an existing folder must not leave the old map's audio, cover or video behind
        foreach (string asset in Directory.GetFiles(mapFolderPath))
        {
            string assetName = Path.GetFileName(asset);

            bool staleAudio = assetName.StartsWith("audio.", StringComparison.OrdinalIgnoreCase) && assetName != $"audio.{map.AudioExt}";
            bool staleCover = assetName == "cover.png" && map.CoverBuffer == null;
            bool staleVideo = assetName == "video.mp4" && !map.HasVideo;

            if (staleAudio || staleCover || staleVideo)
            {
                File.Delete(asset);
            }
        }

        /*
            uint32; ms
            1 byte; quantum
            1 byte OR int32; x
            1 byte OR int32; y
        */

        using var stream = File.Create(Path.Combine(mapFolderPath, "objects.phxmo"));
        // using BinaryWriter bw = new BinaryWriter(stream);
        using (var bw = new BinaryWriter(stream))
        {
            bw.Write((uint)12);
            bw.Write((uint)map.Notes.Length);
            foreach (var note in map.Notes)
            {
                bool quantum = (int)note.X != note.X || (int)note.Y != note.Y || note.X < -1 || note.X > 1 || note.Y < -1 || note.Y > 1;
                bw.Write((uint)note.Millisecond);
                bw.Write(Convert.ToByte(quantum));
                if (quantum)
                {
                    bw.Write((float)note.X);
                    bw.Write((float)note.Y);
                }
                else
                {
                    bw.Write((byte)(note.X + 1));
                    bw.Write((byte)(note.Y + 1));
                }
            }

            bw.Write(0); // timing point count
            bw.Write(0); // brightness count
            bw.Write(0); // contrast count
            bw.Write(0); // saturation count
            bw.Write(0); // blur count
            bw.Write(0); // fov count
            bw.Write(0); // tint count
            bw.Write(0); // position count
            bw.Write(0); // rotation count
            bw.Write(0); // ar factor count
            bw.Write(0); // text count
        }

        void addAsset(string name, byte[] buffer)
        {
            // var asset = archive.CreateEntry(name, CompressionLevel.NoCompression);
            // using var stream = asset.Open();
            // stream.Write(buffer, 0, buffer.Length);

            string assetPath = Path.Combine(mapFolderPath, name);
            File.WriteAllBytes(assetPath, buffer);
        }

        if (map.AudioBuffer != null)
            addAsset($"audio.{map.AudioExt}", map.AudioBuffer);
        if (map.CoverBuffer != null)
            addAsset($"cover.png", map.CoverBuffer);
        // A map encoded into the folder it came from has its video there already
        if (map.HasVideo && (map.VideoFile == null || Path.GetFullPath(map.VideoFile) != Path.GetFullPath(Path.Combine(mapFolderPath, "video.mp4"))))
            addAsset($"video.mp4", map.VideoBuffer);

        File.WriteAllText(Path.Combine(mapFolderPath, "metadata.json"), map.EncodeMeta());

        byte[] hash = Misc.HashFiles([Path.Combine(mapFolderPath, "metadata.json"), Path.Combine(mapFolderPath, "objects.phxmo")]);

        map.MetadataObjectHash = Convert.ToHexStringLower(hash);

        DateTime metadataModified = File.GetLastWriteTime(Path.Combine(mapFolderPath, "metadata.json"));
        DateTime objectsModified = File.GetLastWriteTime(Path.Combine(mapFolderPath, "objects.phxmo"));
        map.LastModifiedMetadata = metadataModified.ToString("O", CultureInfo.InvariantCulture);
        map.LastModifiedNotes = objectsModified.ToString("O", CultureInfo.InvariantCulture);

        map.FolderPath = MapCache.BackSlashToForwardSlash(mapFolderPath);

        int cacheId = MapCache.InsertMap(map);

        if (logBenchmark)
        {
            Logger.Log($"ENCODING {Constants.DEFAULT_MAP_EXT.ToUpper()}: {(Time.GetTicksUsec() - start) / 1000}ms");
        }

        return cacheId;
    }

    public static Map Decode(string path, string audio = null, bool logBenchmark = false, bool save = false)
    {
        // if (!File.Exists(path))
        // {
        //     ToastNotification.Notify($"Invalid file path", 2);
        //     throw Logger.Error($"Invalid file path ({path})");
        // }

        // Extract any .phxm files or encode other formats if needed
        if (File.Exists(path))
        {
            string ext = path.GetExtension().ToLowerInvariant();
            double start = Time.GetTicksUsec();

            if (!IsValidExt(ext))
            {
                _ = ToastNotification.Notify("Unsupported file format", 1);
                throw Logger.Error($"Unsupported file format ({ext})");
            }

            Map map = ext switch
            {
                "phxm" => PHXM(path),
                "sspm" => SSPM(path),
                "txt" => SSMapV1(path, audio),
                "rhm" => RHM(path),
                _ => new(),
            };

            if (logBenchmark)
                Logger.Log($"DECODING {ext.ToUpper()}: {(Time.GetTicksUsec() - start) / 1000}ms");
            if (save)
                Encode(map);

            return map;
        }
        else if (Directory.Exists(path))
        {
            return PHXMFolder(path);
        }
        else
        {
            _ = ToastNotification.Notify("Invalid map path", 2);
            throw Logger.Error($"Invalid map path ({path})");
        }
    }

    public static Map SSMapV1(string path, string audioPath = null)
    {
        string name = path.GetFile().TrimSuffix(".txt");
        var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        Map map;

        try
        {
            byte[] audioBuffer = null;
            string[] split = file.GetLine().Split(",");
            var notes = new Note[split.Length - 1];

            for (int i = 1; i < split.Length; i++)
            {
                string[] subsplit = split[i].Split("|");

                notes[i - 1] = new Note(i - 1, subsplit[2].ToInt(), -subsplit[0].ToFloat() + 1, subsplit[1].ToFloat() - 1);
            }

            if (audioPath != null)
            {
                var audio = Godot.FileAccess.Open(audioPath, Godot.FileAccess.ModeFlags.Read);

                audioBuffer = audio.GetBuffer((long)audio.GetLength());

                audio.Close();
            }

            map = new(path, notes, null, "", name, audioBuffer: audioBuffer);
        }
        catch (Exception exception)
        {
            ToastNotification.Notify("SSMapV1 file corrupted", 2);
            Logger.Error(exception);
            throw;
        }

        file.Close();

        return map;
    }

    public static Map SSPM(string path)
    {
        FileParser file = new(path);
        Map map;

        try
        {
            if (file.GetString(4) != "SS+m")
            {
                throw new("Incorrect file signature");
            }

            ushort version = file.GetUInt16(); // SSPM version

            if (version == 1)
            {
                map = sspmV1(file, path);
            }
            else if (version == 2)
            {
                map = sspmV2(file, path);
            }
            else
            {
                throw new("Invalid SSPM version");
            }
        }
        catch (Exception exception)
        {
            _ = ToastNotification.Notify("SSPM file corrupted", 2);
            Logger.Error(exception);
            throw;
        }

        return map;
    }

    public static Map SSPM(byte[] bytes)
    {
        var file = new FileParser(bytes);
        Map map;

        try
        {
            if (file.GetString(4) != "SS+m")
            {
                throw new("Incorrect file signature");
            }

            ushort version = file.GetUInt16(); // SSPM version

            if (version == 1)
            {
                map = sspmV1(file);
            }
            else if (version == 2)
            {
                map = sspmV2(file);
            }
            else
            {
                throw new("Invalid SSPM version");
            }
        }
        catch (Exception exception)
        {
            ToastNotification.Notify("SSPM file corrupted", 2);
            Logger.Error(exception);
            throw;
        }

        return map;
    }

    private static Map sspmV1(FileParser file, string path = null)
    {
        Map map;

        try
        {
            file.Skip(2); // reserved
            string id = file.GetLine();

            string[] mapName = file.GetLine().Split(" - ", 2);

            string artist = null;
            string song = null;

            if (mapName.Length == 1)
            {
                song = mapName[0].StripEdges();
            }
            else
            {
                artist = mapName[0].StripEdges();
                song = mapName[1].StripEdges();
            }

            string[] mappers = file.GetLine().Split(['&', ',']);

            uint mapLength = file.GetUInt32();
            uint noteCount = file.GetUInt32();

            int difficulty = file.GetUInt8();

            bool hasCover = file.GetUInt8() == 2;
            byte[] coverBuffer = null;
            if (hasCover)
            {
                int coverByteLength = checked((int)file.GetUInt64());
                coverBuffer = file.Get(coverByteLength);
            }

            bool hasAudio = file.GetBool();
            byte[] audioBuffer = null;
            if (hasAudio)
            {
                int audioByteLength = checked((int)file.GetUInt64());
                audioBuffer = file.Get(audioByteLength);
            }

            // Each note takes at least 7 bytes (time, quantum flag, two byte positions)
            checkNoteCount(noteCount, 7, file);

            var notes = new Note[noteCount];

            for (int i = 0; i < noteCount; i++)
            {
                int millisecond = (int)file.GetUInt32();

                bool isQuantum = file.GetBool();

                float x;
                float y;

                if (isQuantum)
                {
                    x = file.GetFloat();
                    y = file.GetFloat();
                }
                else
                {
                    x = file.GetUInt8();
                    y = file.GetUInt8();
                }

                notes[i] = new Note(i, millisecond, x - 1, -y + 1);
            }

            System.Array.Sort(notes);

            for (int i = 0; i < notes.Length; i++)
            {
                notes[i].Index = i;
            }

            map = new(
                path ?? $"{Constants.USER_FOLDER}/maps/{song}_temp.sspm",
                notes,
                id,
                artist,
                song,
                0,
                mappers,
                difficulty,
                null,
                (int)mapLength,
                audioBuffer,
                coverBuffer
            );
        }
        catch (Exception exception)
        {
            ToastNotification.Notify("SSPMV1 file corrupted", 2);
            Logger.Error(exception);
            throw;
        }

        return map;
    }

    private static Map sspmV2(FileParser file, string path = null)
    {
        Map map;

        try
        {
            file.Skip(4); // reserved
            file.Skip(20); // hash

            uint mapLength = file.GetUInt32();
            uint noteCount = file.GetUInt32();

            file.Skip(4); // marker count

            int difficulty = file.Get(1)[0];

            file.Skip(2); // map rating

            bool hasAudio = file.GetBool();
            bool hasCover = file.GetBool();

            file.Skip(1); // 1mod

            ulong customDataOffset = file.GetUInt64();
            ulong customDataLength = file.GetUInt64();

            ulong audioByteOffset = file.GetUInt64();
            ulong audioByteLength = file.GetUInt64();

            ulong coverByteOffset = file.GetUInt64();
            ulong coverByteLength = file.GetUInt64();

            file.Skip(16); // marker definitions offset & marker definitions length

            ulong markerByteOffset = file.GetUInt64();

            file.Skip(8); // marker byte length (can just use notecount)

            uint mapIdLength = file.GetUInt16();
            string id = file.GetString((int)mapIdLength);

            uint mapNameLength = file.GetUInt16();
            string[] mapName = file.GetString((int)mapNameLength).Split(" - ", 2);

            string artist = null;
            string song = null;

            if (mapName.Length == 1)
            {
                song = mapName[0].StripEdges();
            }
            else
            {
                artist = mapName[0].StripEdges();
                song = mapName[1].StripEdges();
            }

            uint songNameLength = file.GetUInt16();

            file.Skip((int)songNameLength); // why is this different?

            uint mapperCount = file.GetUInt16();
            string[] mappers = new string[mapperCount];

            for (int i = 0; i < mapperCount; i++)
            {
                uint mapperNameLength = file.GetUInt16();

                mappers[i] = file.GetString((int)mapperNameLength);
            }

            byte[] audioBuffer = null;
            byte[] coverBuffer = null;
            string difficultyName = null;

            file.Seek(checked((long)customDataOffset));
            file.Skip(2); // skip number of fields, only care about diff name

            if (file.GetString(file.GetUInt16()) == "difficulty_name")
            {
                int length = 0;

                switch (file.Get(1)[0])
                {
                    case 9:
                        length = file.GetUInt16();
                        break;
                    case 11:
                        length = (int)file.GetUInt32();
                        break;
                }

                difficultyName = file.GetString(length);
            }

            if (hasAudio)
            {
                file.Seek(checked((long)audioByteOffset));
                audioBuffer = file.Get(checked((int)audioByteLength));
            }

            if (hasCover)
            {
                file.Seek(checked((long)coverByteOffset));
                coverBuffer = file.Get(checked((int)coverByteLength));
            }

            file.Seek(checked((long)markerByteOffset));

            // Each marker takes at least 8 bytes (time, type, quantum flag, two byte positions)
            checkNoteCount(noteCount, 8, file);

            var notes = new Note[noteCount];

            for (int i = 0; i < noteCount; i++)
            {
                int millisecond = (int)file.GetUInt32();

                file.Skip(1); // marker type, always note

                bool isQuantum = file.GetBool();
                float x;
                float y;

                if (isQuantum)
                {
                    x = file.GetFloat();
                    y = file.GetFloat();
                }
                else
                {
                    x = file.Get(1)[0];
                    y = file.Get(1)[0];
                }

                notes[i] = new Note(0, millisecond, x - 1, -y + 1);
            }

            System.Array.Sort(notes);

            for (int i = 0; i < notes.Length; i++)
            {
                notes[i].Index = i;
            }

            map = new(path, notes, id, artist, song, 0, mappers, difficulty, difficultyName, (int)mapLength, audioBuffer, coverBuffer);
        }
        catch (Exception exception)
        {
            ToastNotification.Notify("SSPMV2 file corrupted", 2);
            Logger.Error(exception);
            throw;
        }

        return map;
    }

    /// <param name="name">What to call the map in messages, if that is not the folder's name</param>
    public static Map PHXMFolder(string path, string name = null)
    {
        // First check if this is a proper phxm map
        if (!File.Exists($"{path}/metadata.json") || !File.Exists($"{path}/objects.phxmo"))
        {
            return null;
        }

        Map map;

        try
        {
            string metadataString = File.ReadAllText($"{path}/metadata.json");
            var metadata = (Dictionary)Json.ParseString(metadataString);

            byte[] objectsBuffer = File.ReadAllBytes($"{path}/objects.phxmo");

            byte[] audioBuffer = null;
            byte[] coverBuffer = null;

            if ((bool)metadata["HasAudio"])
            {
                audioBuffer = File.ReadAllBytes($"{path}/audio.{metadata["AudioExt"]}");
            }

            if ((bool)metadata["HasCover"])
            {
                coverBuffer = File.ReadAllBytes($"{path}/cover.png");
            }

            var notes = DecodePHXMO(objectsBuffer);

            // temp
            metadata.TryGetValue("ArtistLink", out Variant artistLink);
            metadata.TryGetValue("ArtistPlatform", out Variant artistPlatform);
            metadata.TryGetValue("PrettyDifficultyName", out Variant prettyDifficultyName);
            metadata.TryGetValue("EpilepsyWarning", out Variant epilepsyWarning);
            metadata.TryGetValue("Explicit", out Variant isExplicit);
            metadata.TryGetValue("Bpm", out Variant bpm);
            metadata.TryGetValue("Tags", out Variant tags);
            metadata.TryGetValue("ApproachSpeeds", out Variant approachSpeeds);

            byte[] hash = Misc.HashFiles([Path.Combine(path, "metadata.json"), Path.Combine(path, "objects.phxmo")]);

            DateTime metadataModified = File.GetLastWriteTime(Path.Combine(path, "metadata.json"));
            DateTime objectsModified = File.GetLastWriteTime(Path.Combine(path, "objects.phxmo"));

            map = new(
                path,
                notes,
                (string)metadata["ID"],
                (string)metadata["Artist"],
                (string)metadata["Title"],
                0,
                (string[])metadata["Mappers"],
                (int)metadata["Difficulty"],
                (string)metadata["DifficultyName"],
                (int)metadata["Length"],
                audioBuffer,
                coverBuffer,
                null,
                false,
                (string)artistLink ?? "",
                (string)artistPlatform ?? ""
            )
            {
                // Also one the player put there, which the metadata does not know about
                VideoFile = File.Exists($"{path}/video.mp4") ? $"{path}/video.mp4" : null,
                MetadataObjectHash = Convert.ToHexStringLower(hash),
                PrettyDifficultyName = prettyDifficultyName.VariantType == Variant.Type.String ? (string)prettyDifficultyName : "",
                EpilepsyWarning = epilepsyWarning.VariantType == Variant.Type.Bool && (bool)epilepsyWarning,
                Explicit = isExplicit.VariantType == Variant.Type.Bool && (bool)isExplicit,
                Bpm =
                    bpm.VariantType is Variant.Type.Float or Variant.Type.Int && bpm.AsDouble() is >= MapTiming.MIN_BPM and <= MapTiming.MAX_BPM
                        ? bpm.AsDouble()
                        : 0,
                Tags = tags.VariantType == Variant.Type.String ? util.String.SanitizeControlCharacters((string)tags) : "",
                ApproachSpeeds = MapTiming.ParseApproachSpeeds(approachSpeeds),
                LastModifiedMetadata = metadataModified.ToString("O", CultureInfo.InvariantCulture),
                LastModifiedNotes = objectsModified.ToString("O", CultureInfo.InvariantCulture),
            };
            // map.MetadataObjectHash = BitConverter.ToString(hash).Replace("-", "").ToLower();
            // map.LastModifiedMetadata = metadataModified.ToString();
            // map.LastModifiedNotes = objectsModified.ToString();
        }
        catch (Exception exception)
        {
            _ = ToastNotification.Notify(
                I18n.Tr("{0} is not the proper format!", name ?? Path.GetFileNameWithoutExtension(path)),
                2,
                autoTraslate: false
            );
            Logger.Error(exception);
            throw;
        }

        return map;
    }

    public static Map PHXM(string path)
    {
        string mapDirectory = $"{Constants.USER_FOLDER}/maps";

        string extractedFolderPath = MapUtil.FolderFor(Path.GetFileNameWithoutExtension(path));

        if (extractedFolderPath == null)
        {
            _ = ToastNotification.Notify("Invalid map path", 2);
            throw new InvalidDataException($"{path} has no name to import it under");
        }

        // Extract next to the target first, so a corrupt or truncated .phxm can't destroy an installed
        // copy of the same map. The cache row is kept: re-encoding updates it with the user's
        // favorite, offset and play count intact
        string stagingFolderPath = Path.Combine(mapDirectory, $".importing-{Guid.NewGuid():N}");
        string replacedFolderPath = Path.Combine(mapDirectory, $".replaced-{Guid.NewGuid():N}");
        Map map;

        try
        {
            ZipFile.ExtractToDirectory(path, stagingFolderPath);

            if (!File.Exists(Path.Combine(stagingFolderPath, "metadata.json")) || !File.Exists(Path.Combine(stagingFolderPath, "objects.phxmo")))
            {
                throw new InvalidDataException($"{path} is missing metadata.json or objects.phxmo");
            }

            // Throws if the map can't be read
            map = PHXMFolder(stagingFolderPath, Path.GetFileName(extractedFolderPath));

            if (Directory.Exists(extractedFolderPath))
            {
                Directory.Move(extractedFolderPath, replacedFolderPath);
            }

            try
            {
                Directory.Move(stagingFolderPath, extractedFolderPath);
            }
            catch when (Directory.Exists(replacedFolderPath))
            {
                Directory.Move(replacedFolderPath, extractedFolderPath);
                throw;
            }
        }
        finally
        {
            deleteFolder(stagingFolderPath);
        }

        deleteFolder(replacedFolderPath);

        map.FolderPath = extractedFolderPath;
        map.Name = Map.NameFromPath(extractedFolderPath);
        map.VideoFile = map.VideoFile != null ? $"{extractedFolderPath}/video.mp4" : null;

        static void deleteFolder(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
            }
        }

        string fullPath = Path.GetFullPath(path);
        string fullMapDirectory = Path.GetFullPath(mapDirectory);
        string relativePath = Path.GetRelativePath(fullMapDirectory, fullPath);
        if (!relativePath.StartsWith("..") && !Path.IsPathRooted(relativePath))
        {
            File.Delete(path);
        }

        return map;
    }

    public static Note[] DecodePHXMO(string path)
    {
        FileParser objects = new(path);

        return DecodePHXMO(objects.Buffer);
    }

    public static Note[] DecodePHXMO(byte[] buffer)
    {
        FileParser objects = new(buffer);
        _ = objects.GetUInt32();
        uint noteCount = objects.GetUInt32();

        // Each note takes at least 7 bytes (time, quantum flag, two byte positions)
        checkNoteCount(noteCount, 7, objects);

        var notes = new Note[noteCount];

        for (int i = 0; i < noteCount; i++)
        {
            int ms = (int)objects.GetUInt32();
            bool quantum = objects.GetBool();
            float x;
            float y;

            if (quantum)
            {
                x = objects.GetFloat();
                y = objects.GetFloat();
            }
            else
            {
                x = objects.Get(1)[0] - 1;
                y = objects.Get(1)[0] - 1;
            }

            notes[i] = new(i, ms, x, y);
        }

        return notes;
    }

    /// <summary>
    /// Rejects a note count from a file header that can't fit in the bytes left, before an array is allocated for it
    /// </summary>
    private static void checkNoteCount(uint noteCount, int minBytesPerNote, FileParser file)
    {
        if ((long)noteCount * minBytesPerNote > file.Remaining)
        {
            throw new InvalidDataException($"Note count {noteCount} does not fit in the remaining {file.Remaining} bytes");
        }
    }

    public static Map RHM(string path)
    {
        Map map;

        try
        {
            using var file = ZipFile.OpenRead(path);

            byte[] mapBuffer = getZipEntryBuffer(file, "map");
            var mapData = (Dictionary)Json.ParseString(Encoding.UTF8.GetString(mapBuffer));

            var noteData = (Godot.Collections.Array)mapData["Notes"];
            var notes = new Note[noteData.Count];

            for (int i = 0; i < notes.Length; i++)
            {
                var note = (Dictionary)noteData[i];

                notes[i] = new(i, (int)note["Time"], (float)note["X"] - 1, 1 - (float)note["Y"]);
            }

            string artist = null,
                title = null;
            string[] split = ((string)mapData["Title"]).Split(" - ");

            if (split.Length == 1)
            {
                title = split[0];
            }
            else if (split.Length > 1)
            {
                artist = split[0];
                title = split[1..split.Length].Join(" - ");
            }

            string[] mappers = (string[])mapData["Mappers"];
            int difficulty = (int)mapData["Difficulty"];
            string difficultyName = (string)mapData["CustomDifficultyName"];

            string audioPath = file.GetEntry("audio")?.Name ?? (string)mapData["AudioFileName"];

            byte[] audioBuffer = getZipEntryBuffer(file, audioPath);

            // The cover is optional, and its entry is not always named after the mapper's image file
            string imagePath = mapData.TryGetValue("ImagePath", out Variant image) ? (string)image : null;
            string coverPath =
                file.GetEntry("cover") != null ? "cover"
                : !string.IsNullOrEmpty(imagePath) && file.GetEntry(imagePath) != null ? imagePath
                : null;
            byte[] coverBuffer = coverPath != null ? getZipEntryBuffer(file, coverPath) : null;

            map = new(
                path,
                notes,
                null,
                artist ?? "",
                title ?? "",
                0,
                mappers,
                difficulty,
                difficultyName,
                notes[^1].Millisecond,
                audioBuffer,
                coverBuffer
            );
        }
        catch (Exception exception)
        {
            ToastNotification.Notify("RHM file corrupted", 2);
            Logger.Error(exception);
            throw;
        }

        return map;
    }

    private static byte[] getZipEntryBuffer(ZipArchive file, string entryName)
    {
        ZipArchiveEntry entry = file.GetEntry(entryName) ?? throw new($"ZipArchiveEntry {entryName} is missing!");
        using Stream stream = entry.Open();
        using MemoryStream memoryStream = new();

        stream.CopyTo(memoryStream);

        // GetBuffer would return the whole internal buffer, zero padding included
        return memoryStream.ToArray();
    }
}
