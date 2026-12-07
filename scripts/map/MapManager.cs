using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using util;

public partial class MapManager : Node
{
    public static Bindable<Map> Selected { get; set; } = new(null);

    public static List<Map> Maps { get; set; } = [];

    public static event Action<Map> MapDeleted;

    public static event Action<Map> MapUpdated;

    public static bool Initialized = false;

    public static event Action<List<Map>> MapsInitialized;

    public override void _Ready()
    {
        MapCache.Initialize();
        Task.Run(async () =>
        {
            try
            {
                // Rhythia (readied after this autoload) migrates legacy map files into the same SQLite cache.
                // Running the full sync alongside it could delete rows for folders it creates or duplicate inserts,
                // so wait for it; that also guarantees TempMode is parsed before Load checks it
                await Rhythia.LEGACY_MAPS_MIGRATED.Task;

                MapCache.Load(true);
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
            }
            finally
            {
                // Subscribers (sound, menus, the loading screen) touch nodes, so announce on the main thread.
                // This also makes the loading screen's "initialized yet?" check race-free
                Callable
                    .From(() =>
                    {
                        if (!Initialized)
                        {
                            Initialized = true;
                            MapsInitialized?.Invoke(Maps ?? []);
                        }
                    })
                    .CallDeferred();
            }
        });
    }

    public static void Select(Map map)
    {
        Selected.Value = GetMapById(map.Id);
    }

    public static Map GetMapById(int id)
    {
        //     return Maps.Where(x => x.Id == id).First();
        return Maps.FirstOrDefault(x => x.Id == id);
    }

    /// <summary>
    /// The library entry whose map folder is <paramref name="path"/>, or null
    /// </summary>
    public static Map GetMapByFolder(string path)
    {
        string name = Path.GetFileName((path ?? "").TrimEnd('/', '\\'));

        return name == "" ? null : Maps.FirstOrDefault(x => x.Name == name);
    }

    public static void Update(Map map)
    {
        MapCache.UpdateMap(map);

        // The listeners rebuild menus, and maps are also loaded on worker threads
        if (OS.GetThreadCallerId() == OS.GetMainThreadId())
        {
            MapUpdated?.Invoke(map);
        }
        else
        {
            Callable.From(() => MapUpdated?.Invoke(map)).CallDeferred();
        }
    }

    public static void InsertVideo(Map map, string path)
    {
        Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        byte[] videoBuffer = file.GetBuffer((long)file.GetLength());
        file.Close();

        map.VideoBuffer = videoBuffer;

        var oldmap = MapParser.Decode(map.FolderPath);

        map.Mappers = map.CachedMappers.Split("_");
        map.AudioBuffer = oldmap.AudioBuffer;
        map.CoverBuffer = oldmap.CoverBuffer;

        Directory.Delete(map.FolderPath);

        MapParser.Encode(map);
        map.FolderPath = MapCache.GetMd5Checksum(map.FolderPath);
        Update(map);
    }

    public static void RemoveVideo(Map map)
    {
        _ = Godot.FileAccess.Open(map.FolderPath, Godot.FileAccess.ModeFlags.Read);

        map.VideoBuffer = null;

        var oldmap = MapParser.Decode(map.FolderPath);

        map.Mappers = map.PrettyMappers.Split(" ");
        map.AudioBuffer = oldmap.AudioBuffer;
        map.CoverBuffer = oldmap.CoverBuffer;

        File.Delete(map.FolderPath);

        MapParser.Encode(map);
        map.MetadataObjectHash = MapCache.GetMd5Checksum(map.FolderPath);
        Update(map);
    }

    public static void Delete(Map map)
    {
        try
        {
            if (Directory.Exists(map.FolderPath) && !MapUtil.IsInsideLibrary(map.FolderPath))
            {
                Logger.Error($"Unable to delete map: {map.FolderPath} is not in the maps folder");
                return;
            }

            try
            {
                Directory.Delete(map.FolderPath, true);
                if (!Directory.Exists(map.FolderPath))
                {
                    Logger.Log($"{map.Title} has been deleted");
                }
            }
            catch
            {
                if (File.Exists(map.FolderPath) || Directory.Exists(map.FolderPath))
                {
                    Logger.Error("Unable to delete map");
                    return;
                }
            }

            MapCache.RemoveMap(map);
            Maps.RemoveAll(x => x.Id == map.Id);

            Callable
                .From(() =>
                {
                    _ = ToastNotification.Notify(I18n.Tr("Deleted {0}!", map.PrettyTitle), autoTraslate: false);
                })
                .CallDeferred();
            Callable.From(() => MapDeleted?.Invoke(map)).CallDeferred();
        }
        catch (Exception e)
        {
            Logger.Error(e.Message);
        }
    }

    public static void Sanitize(Map map)
    {
        static string sanitize(string text) => util.String.SanitizeZalgo(util.String.SanitizeControlCharacters(text ?? ""));

        string sanitizedArtist = sanitize(map.Artist);
        string sanitizedTitle = sanitize(map.Title);
        string sanitizedPrettyTitle = sanitize(map.PrettyTitle);
        string sanitizedMappers = sanitize(map.PrettyMappers);
        string sanitizedDiffName = sanitize(map.DifficultyName);

        bool updated =
            sanitizedArtist != map.Artist
            || sanitizedTitle != map.Title
            || sanitizedPrettyTitle != map.PrettyTitle
            || sanitizedMappers != map.PrettyMappers
            || sanitizedDiffName != map.DifficultyName;

        if (updated)
        {
            map.Artist = sanitizedArtist;
            map.Title = sanitizedTitle;
            map.PrettyTitle = sanitizedPrettyTitle;
            map.PrettyMappers = sanitizedMappers;
            map.DifficultyName = sanitizedDiffName;

            // A map that was only just read is not in the library yet
            if (map.Id != 0)
            {
                Update(map);
            }

            Logger.Log($"Sanitized map {map.Name}");
        }
    }

    public static string MapsFolder => $"{Constants.USER_FOLDER}/maps";
}
