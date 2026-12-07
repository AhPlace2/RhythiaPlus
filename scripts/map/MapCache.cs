using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using util;

public static class MapCache
{
    public static Bindable<int> FilesToSync = new(0);
    public static Bindable<int> FilesSynced = new(0);
    public static event Action<int> OnFilesSyncFinished;
    public static bool OldCacheFormat = false;
    public static List<string> MapsToBeFavorited = [];

    public static void Initialize()
    {
        DatabaseService.Connection.CreateTable<Map>();
    }

    public static void Load(bool fullSync)
    {
        if (Rhythia.TempMode)
        {
            return;
        }

        try
        {
            // Map files (.phxm, .sspm, etc) go first since they will be encoded to folders after they get parsed in MapParser.cs -fog
            List<string> mapsList =
            [
                .. Directory.GetFiles(MapUtil.MapsFolder, $"*.{Constants.DEFAULT_MAP_EXT}", SearchOption.AllDirectories),
                .. Directory.GetDirectories(MapUtil.MapsFolder, "*", SearchOption.AllDirectories),
            ];

            string[] toParseMaps = [.. mapsList];

            if (fullSync)
            {
                syncFiles(toParseMaps);
                addNonCachedFiles(toParseMaps);

                // Old caching format used to just extract .phxm files, essentially doubling your game size
                if (OldCacheFormat && Directory.Exists($"{Constants.USER_FOLDER}/cache/maps"))
                {
                    Directory.Delete($"{Constants.USER_FOLDER}/cache/maps", true);
                }

                OnFilesSyncFinished?.Invoke(FilesSynced.Value);
                FilesToSync.Value = 0;
                FilesSynced.Value = 0;
            }

            OrderAndSetMaps();
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
            OrderAndSetMaps();
        }
    }

    private static void syncFiles(string[] toParseMaps)
    {
        var maps = FetchAll();

        if (maps.Count > 0)
        {
            if (maps[0].CacheVersion is null || maps[0].CacheVersion <= 1)
            {
                OldCacheFormat = true;
                Logger.Log("Old map cache detected! Re-converting...");
            }
        }

        FilesToSync.Value = maps.Count;
        FilesSynced.Value = 0;

        for (int i = 0; i < toParseMaps.Length; i++)
        {
            toParseMaps[i] = BackSlashToForwardSlash(toParseMaps[i]);
        }

        var mapsHashSet = toParseMaps.ToHashSet();
        var movedMaps = findUnlistedMaps(maps, toParseMaps);

        // Debug Variables that will be printed in case of problems
        int deletedMapInt = 0;
        int convertedMaps = 0;

        foreach (var map in maps)
        {
            try
            {
                if (!syncMap(map, mapsHashSet, movedMaps))
                {
                    deletedMapInt++;
                }
            }
            catch (Exception exception)
            {
                // One map that can't be read right now must not stop the rest; it stays in the library as it was
                Logger.Error(exception);
                Logger.Log($"Failed to sync map {map.FolderPath}");
            }

            FilesSynced.Value++;
        }

        if (deletedMapInt > 0)
        {
            Logger.Log($"Removed {deletedMapInt} maps from the cache.");
        }
        if (convertedMaps > 0)
        {
            Logger.Log($"Converted {convertedMaps} maps from the old cache.");
        }
    }

    /// <summary>
    /// The map folders no library entry points at, by folder name: new maps, and maps that were moved to another folder
    /// </summary>
    private static Dictionary<string, List<string>> findUnlistedMaps(List<Map> maps, string[] paths)
    {
        var listed = maps.Select(map => BackSlashToForwardSlash(map.FolderPath)).ToHashSet();

        return paths
            .Where(path => !listed.Contains(path) && isMapFolder(path))
            .GroupBy(path => Path.GetFileName(path))
            .ToDictionary(group => group.Key, group => group.ToList());
    }

    /// <summary>
    /// Where the map went when its folder was moved, or null. Copies with the same folder name are told apart by content
    /// </summary>
    private static string findMovedMap(Map map, string folderName, Dictionary<string, List<string>> movedMaps)
    {
        if (!movedMaps.TryGetValue(folderName, out List<string> folders) || folders.Count == 0)
        {
            return null;
        }

        string found = folders.Count == 1 ? folders[0] : folders.Find(path => GetMd5Checksum(path) == map.MetadataObjectHash) ?? folders[0];
        folders.Remove(found);

        return found;
    }

    /// <summary>
    /// Brings a library entry up to date with its folder. Returns false when the folder is gone and the entry with it.
    /// </summary>
    private static bool syncMap(Map map, HashSet<string> folders, Dictionary<string, List<string>> movedMaps)
    {
        string mapPath = BackSlashToForwardSlash(map.FolderPath);

        // Entries from another user folder (a Rhythia import, or a moved user folder) keep absolute paths
        // into the old location. Re-point them at the same map folder here instead of deleting the row,
        // which would lose the map's favorite, collection, offset and play count
        if (!folders.Contains(mapPath))
        {
            // FolderFor also finds entries saved with a trailing dot or space, which Windows leaves off the folder
            string relocatedPath = BackSlashToForwardSlash(MapUtil.FolderFor(Path.GetFileName(mapPath)) ?? mapPath);

            if (folders.Contains(relocatedPath))
            {
                mapPath = relocatedPath;
            }
        }

        // Also when the old folder is still there without the map, such as one that now holds several maps
        if (!folders.Contains(mapPath) || !isMapFolder(mapPath))
        {
            mapPath = findMovedMap(map, Path.GetFileName(mapPath), movedMaps) ?? mapPath;
        }

        // Older entries can have mixed separators, store them normalized so path lookups match
        // Names used to be cut at the first dot of the folder name ("feat. x"), which broke audio/cover paths
        string folderName = Path.GetFileName(mapPath);
        bool nameBroken = Directory.Exists(mapPath) && map.Name != folderName;

        if (map.FolderPath != mapPath || nameBroken)
        {
            map.FolderPath = mapPath;

            if (nameBroken)
            {
                map.Name = folderName;
            }

            UpdateMap(map);
        }

        if (OldCacheFormat && map.Favorite)
        {
            // The new cache re-writes it from scratch with a new format, so we will need to store these for later
            MapsToBeFavorited.Add(map.Name);
        }

        if (folders.Contains(mapPath))
        {
            if (!isMapFolder(mapPath))
            {
                Logger.Log($"{mapPath} has no map files anymore, removing it from the cache");
                DatabaseService.Connection.Delete(map);
                return false;
            }

            DateTime metadataModifiedDate = File.GetLastWriteTime(Path.Combine(mapPath, "metadata.json"));
            DateTime objectModifiedDate = File.GetLastWriteTime(Path.Combine(mapPath, "objects.phxmo"));

            // Time must be converted to string because the SQLite library doesn't support DateTime types -fog
            string metadataResult = metadataModifiedDate.ToString("O", CultureInfo.InvariantCulture);
            string notesResult = objectModifiedDate.ToString("O", CultureInfo.InvariantCulture);

            bool metadataCheck = map.LastModifiedMetadata == metadataResult;
            bool objectsCheck = map.LastModifiedNotes == notesResult;

            // Last modified comes before checksum since it is faster -fog
            if (metadataCheck && objectsCheck)
            {
                return true;
            }

            string checksum = GetMd5Checksum(mapPath);
            if (map.MetadataObjectHash == checksum)
            {
                // Content is unchanged but the timestamps moved (timezone/DST change, copied folder),
                // store them so the next startup takes the fast path again
                map.LastModifiedMetadata = metadataResult;
                map.LastModifiedNotes = notesResult;
                UpdateMap(map);
                return true;
            }

            Map newMap;

            try
            {
                newMap = MapParser.Decode(mapPath, null, false, true);
            }
            catch (Exception ex)
            {
                // Never delete the user's files here, a failed parse is not proof the map is broken
                Logger.Error(ex);
                Logger.Log($"Failed to re-sync cached map {mapPath}, removing it from the cache");
                DatabaseService.Connection.Delete(map);
                return true;
            }

            newMap.LastModifiedMetadata = metadataResult;
            newMap.LastModifiedNotes = notesResult;

            newMap.Id = map.Id;
            newMap.MetadataObjectHash = checksum;
            copyUserState(map, newMap);

            DatabaseService.Connection.Update(newMap);
            Logger.Log($"Updated cached map: {newMap.Name}");
            return true;
        }
        else
        {
            // Only the entry goes: a folder with the map's name can hold other maps
            DatabaseService.Connection.Delete(map);
            return false;
        }
    }

    private static bool isMapFolder(string path) => File.Exists($"{path}/metadata.json") && File.Exists($"{path}/objects.phxmo");

    private static void addNonCachedFiles(string[] toParseMaps)
    {
        var maps = FetchAll();

        HashSet<string> hashSet = [];
        HashSet<string> names = [];

        foreach (var map in maps)
        {
            hashSet.Add(BackSlashToForwardSlash(map.FolderPath));
            names.Add(map.Name);
        }

        // Folders without map files, such as the empty "default" one from older versions, are not maps
        string[] newMaps =
        [
            .. toParseMaps.Where(path => !hashSet.Contains(BackSlashToForwardSlash(path)) && (File.Exists(path) || isMapFolder(path))),
        ];

        FilesToSync.Value = newMaps.Length;
        FilesSynced.Value = 0;

        Logger.Log($"Found {toParseMaps.Length} maps\nFiles To Sync: {FilesToSync.Value}");

        foreach (string toParseMap in newMaps)
        {
            try
            {
                // Scores and replays go by the folder name, so a second map with it would take over the first one's entry
                if (!File.Exists(toParseMap) && names.Contains(Path.GetFileName(toParseMap)))
                {
                    Logger.Log($"Left out {toParseMap}, another map folder has the same name");
                    FilesSynced.Value++;
                    continue;
                }

                var map = MapParser.Decode(toParseMap);
                if (map is null)
                {
                    // Directory.Delete(toParseMap, true);
                    Logger.Log($"Failed to add map non-cached map {toParseMap}");
                    continue;
                }

                // .phxm files are extracted to a folder by the parser, so keep the folder path it returned
                map.FolderPath = BackSlashToForwardSlash(map.FolderPath ?? toParseMap);
                map.MetadataObjectHash = GetMd5Checksum(map.FolderPath);

                if (OldCacheFormat)
                {
                    if (MapsToBeFavorited.Contains(map.Name))
                    {
                        map.Favorite = true;
                    }
                }

                InsertMap(map);
                names.Add(map.Name);
            }
            catch (Exception exception)
            {
                // Directory.Delete(toParseMap, true);
                Logger.Log($"Failed to add map non-cached map {toParseMap}");
                Logger.Error(exception);
            }

            FilesSynced.Value++;
        }

        Logger.Log($"Files Synced: {FilesSynced.Value}");
    }

    public static int InsertMap(Map map)
    {
        var updated = DatabaseService.Connection.Find<Map>(x => x.Name == map.Name);

        try
        {
            // A map with the same name lives in the same folder, which Encode has just overwritten, so it is
            // the same library entry even when the content changed; inserting would duplicate the row
            if (updated != null)
            {
                map.Id = updated.Id;
                copyUserState(updated, map);
                UpdateMap(map);
                return map.Id;
            }

            DatabaseService.Connection.Insert(map);

            return DatabaseService.Connection.Get<Map>(x => x.MetadataObjectHash == map.MetadataObjectHash).Id;
        }
        catch (Exception e)
        {
            Logger.Error(e.Message);
            return -1;
        }
    }

    /// <summary>
    /// Carries user-owned data (favorite, play count, offset, collection) over when a cached map entry is replaced by a freshly parsed one
    /// </summary>
    private static void copyUserState(Map from, Map to)
    {
        to.Favorite = from.Favorite;
        to.LocalOffset = from.LocalOffset;
        to.VideoOff = from.VideoOff;
        to.Bookmarks = from.Bookmarks;

        if (string.IsNullOrEmpty(to.Collection))
        {
            to.Collection = from.Collection;
        }
        to.PlayCount = Math.Max(to.PlayCount, from.PlayCount);
    }

    public static void UpdateMap(Map map)
    {
        try
        {
            DatabaseService.Connection.Update(map);
        }
        catch (Exception e)
        {
            Logger.Error(e.Message);
        }
    }

    public static void RemoveMap(Map map)
    {
        try
        {
            DatabaseService.Connection.Delete(map);
        }
        catch (Exception e)
        {
            Logger.Error(e.Message);
        }
    }

    public static void OrderAndSetMaps()
    {
        var maps = FetchAll();

        countNotes(maps);

        // only covers on screen are loaded to prevent excessive VRAM usage

        if (maps.Count < 1)
        {
            MapManager.Maps = [];
            return;
        }

        var sortedMaps = maps.Where(x => x.Favorite).OrderBy(x => x.PrettyTitle).ToList();

        sortedMaps.AddRange(maps.Where(x => !x.Favorite).OrderBy(x => x.PrettyTitle));

        // The menus hold on to the maps they show. Keep those objects: a second one for the same row would write its
        // outdated favorite, offset and play count over the other's
        var known = new Dictionary<int, Map>();

        foreach (var map in MapManager.Maps ?? [])
        {
            known[map.Id] = map;
        }

        for (int i = 0; i < sortedMaps.Count; i++)
        {
            if (known.TryGetValue(sortedMaps[i].Id, out Map map))
            {
                copyRow(sortedMaps[i], map);
                sortedMaps[i] = map;
            }

            MapManager.Sanitize(sortedMaps[i]);
        }

        MapManager.Maps = sortedMaps;
    }

    /// <summary>
    /// Fills in the note count of entries from before it was saved, from the start of the notes file
    /// </summary>
    private static void countNotes(List<Map> maps)
    {
        List<Map> counted = [];
        byte[] header = new byte[8];

        foreach (Map map in maps.Where(map => map.NoteCount == 0))
        {
            try
            {
                using FileStream file = File.OpenRead($"{MapUtil.ContentFolder(map)}/objects.phxmo");
                file.ReadExactly(header);
                map.NoteCount = (int)Math.Min(BitConverter.ToUInt32(header, 4), int.MaxValue);
                counted.Add(map);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Stays 0 and is tried again the next time
            }
        }

        if (counted.Count > 0)
        {
            DatabaseService.Connection.UpdateAll(counted);
        }
    }

    private static void copyRow(Map from, Map to)
    {
        bool contentChanged =
            from.Name != to.Name
            || from.MetadataObjectHash != to.MetadataObjectHash
            || from.LastModifiedMetadata != to.LastModifiedMetadata
            || from.LastModifiedNotes != to.LastModifiedNotes;

        foreach (var column in DatabaseService.Connection.GetMapping<Map>().Columns)
        {
            column.SetValue(to, column.GetValue(from));
        }

        if (contentChanged)
        {
            to.ForgetContent();
        }
    }

    public static string GetMd5Checksum(string path)
    {
        string metadataPath = Path.Combine(path, "metadata.json");
        string objectsPath = Path.Combine(path, "objects.phxmo");
        byte[] hash = Misc.HashFiles([metadataPath, objectsPath]);

        return Convert.ToHexStringLower(hash);
    }

    public static List<Map> FetchAll() => [.. DatabaseService.Connection.Table<Map>()];

    public static string BackSlashToForwardSlash(string path) => path.Replace("\\", "/");
}
