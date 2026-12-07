using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Maps from the Community server, which the Rhythia project's own map browser uses
/// </summary>
public partial class BrowseMenu
{
    private const string community_host = "rhythia-api.nyarw.moe";
    private const int community_page_size = 50;
    private const int max_map_name_length = 120;

    private static readonly Uri community_url = new($"https://{community_host}/");
    private static readonly string[] community_sorts = ["createdAt", "difficulty", "length"];

    /// <summary>
    /// Note hashes of installed maps by objects file, with the time the file was changed
    /// </summary>
    private static readonly ConcurrentDictionary<string, (DateTime Modified, string Hash)> library_hashes = [];

    private OptionButton communitySort;
    private MenuButton communityDifficulty;
    private CheckBox notableOnly;

    private HBoxContainer buildCommunityOptions()
    {
        HBoxContainer options = optionRow();

        communityDifficulty = new MenuButton
        {
            Name = "CommunityDifficulty",
            Flat = false,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "Pick one or more difficulties",
            Icon = mapSort.GetThemeIcon("arrow"),
            IconAlignment = HorizontalAlignment.Right,
        };

        PopupMenu menu = communityDifficulty.GetPopup();
        menu.HideOnCheckableItemSelection = false;

        for (int i = 0; i < Constants.DIFFICULTIES.Length; i++)
        {
            menu.AddCheckItem(Constants.DIFFICULTIES[i], i);
        }

        menu.IndexPressed += index =>
        {
            menu.ToggleItemChecked((int)index);
            updateDifficultyText();

            // Several are often picked in a row
            searchAfterTyping();
        };
        updateDifficultyText();
        options.AddChild(communityDifficulty);

        communitySort = optionButton(["Newest", "Difficulty", "Length"]);
        communitySort.Name = "CommunitySort";
        communitySort.ItemSelected += _ => refresh();
        options.AddChild(communitySort);

        notableOnly = new CheckBox
        {
            Name = "Notable",
            Text = "Notable mappers",
            FocusMode = FocusModeEnum.None,
            TooltipText = "Only show maps by mappers the Community server marks as notable",
        };
        notableOnly.Toggled += _ => refresh();
        options.AddChild(notableOnly);

        return options;
    }

    private int[] pickedDifficulties()
    {
        PopupMenu menu = communityDifficulty.GetPopup();

        return [.. Enumerable.Range(0, menu.ItemCount).Where(menu.IsItemChecked)];
    }

    private void updateDifficultyText()
    {
        int[] picked = pickedDifficulties();

        communityDifficulty.Text = picked.Length == 0 ? "Any difficulty" : string.Join(", ", picked.Select(i => Constants.DIFFICULTIES[i]));
    }

    private async Task loadCommunityMaps(int version)
    {
        var query = new Dictionary<string, string>
        {
            ["limit"] = community_page_size.ToString(CultureInfo.InvariantCulture),
            ["offset"] = ((page - 1) * community_page_size).ToString(CultureInfo.InvariantCulture),
            ["sortBy"] = community_sorts[Math.Max(0, communitySort.Selected)],
            ["sortDirection"] = descending ? "desc" : "asc",
        };

        if (search.Text.Trim() is { Length: > 0 } text)
        {
            query["query"] = text;
        }

        if (pickedDifficulties() is { Length: > 0 } difficulties)
        {
            query["difficulty"] = string.Join(',', difficulties);
        }

        if (notableOnly.ButtonPressed)
        {
            query["notable"] = "true";
        }

        using JsonDocument document = await getCommunity("maps", query);

        if (version != requestVersion)
        {
            return;
        }

        JsonElement root = document.RootElement;

        if (!root.TryGetProperty("maps", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Unexpected response");
        }

        List<OnlineMap> maps = [.. entries.EnumerateArray().Select(parseCommunityMap)];
        Map[] library = [.. MapManager.Maps ?? []];

        // Reads note files of installed maps, so not on the main thread
        await Task.Run(() =>
        {
            foreach (OnlineMap map in maps)
            {
                map.LibraryMap =
                    FindByNotes(library, map.NoteHash, map.Length)
                    ?? FindLibraryMap(library, map.LibraryName, map.Title, map.FirstMapper, map.Difficulty, map.Length);
            }
        });

        if (version != requestVersion)
        {
            return;
        }

        totalResults = getInt(root, "total");
        totalPages = Math.Max(1, (int)Math.Ceiling(totalResults / (double)community_page_size));

        foreach (OnlineMap map in maps)
        {
            // Deleted, or the library reloaded, while the files were read
            map.LibraryMap = map.LibraryMap == null ? null : MapManager.Maps?.FirstOrDefault(other => other.Name == map.LibraryMap.Name);
            addMap(map);
        }
    }

    private static OnlineMap parseCommunityMap(JsonElement entry)
    {
        string artist = clean(getString(entry, "artist")).Trim();
        string title = clean(getString(entry, "title")).Trim();
        string difficultyName = clean(getString(entry, "difficultyName")).Trim();
        string legacyId = getString(entry, "legacyId");
        string id = getString(entry, "id");

        var map = new OnlineMap
        {
            Source = MapSource.Community,
            Id = id,
            Title = artist == "" ? title : $"{artist} - {title}",
            LibraryName = communityMapName(legacyId, id),
            File = communityFile(getString(entry, "fileUrl")),
            Audio = communityFile(getString(entry, "audioUrl")),
            Status = getString(entry, "status"),
            Length = getDouble(entry, "length"),
            Notes = getInt(entry, "noteCount"),
            NoteHash = getString(entry, "noteHash"),
            Difficulty = Math.Clamp(getInt(entry, "difficulty"), 0, Constants.DIFFICULTIES.Length - 1),
        };

        map.DifficultyName = difficultyName == "" ? Constants.DIFFICULTIES[map.Difficulty] : difficultyName;

        if (entry.TryGetProperty("mappers", out JsonElement mappers) && mappers.ValueKind == JsonValueKind.Array)
        {
            string[] names = [.. mappers.EnumerateArray().Select(mapper => clean(getString(mapper, "name")))];

            map.Owner = string.Join(", ", names);
            map.FirstMapper = names.FirstOrDefault() ?? "";
            map.Notable = mappers.EnumerateArray().Any(mapper => getBool(mapper, "isNotable"));
        }

        if (entry.TryGetProperty("covers", out JsonElement covers) && covers.ValueKind == JsonValueKind.Object)
        {
            map.Cover = communityFile(getString(covers, "256"));
            map.LargeCover = communityFile(getString(covers, "512"));
            map.Image = map.LargeCover;
        }

        if (
            DateTime.TryParse(
                getString(entry, "createdAt"),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out DateTime created
            )
        )
        {
            map.Created = created;
        }

        return map;
    }

    /// <summary>
    /// Full address of a file the server lists with a relative one
    /// </summary>
    private static string communityFile(string path) =>
        !string.IsNullOrEmpty(path) && Uri.TryCreate(community_url, path, out Uri uri) ? uri.AbsoluteUri : "";

    /// <summary>
    /// Folder name for a Community map. Only digits would look like a map from rhythia.com.
    /// </summary>
    private static string communityMapName(string legacyId, string id)
    {
        string name = sanitizeFileName(string.IsNullOrWhiteSpace(legacyId) ? id : legacyId);

        if (name.Length > max_map_name_length)
        {
            // The end can hold the map's rhythia.com id
            name = sanitizeFileName(name[..(max_map_name_length - 20)] + name[^20..]);
        }

        return name.All(char.IsAsciiDigit) ? $"community_{name}" : name;
    }

    /// <summary>
    /// A map name no folder in the library has yet: importing over an existing one would replace that map
    /// </summary>
    private static string freeMapName(string name)
    {
        string free = name;

        // A map sorted into another folder still has its name
        for (int suffix = 2; Directory.Exists(Path.Combine(MapUtil.MapsFolder, free)) || MapManager.Maps.Any(map => map.Name == free); suffix++)
        {
            free = $"{name}-{suffix}";
        }

        return free;
    }

    /// <summary>
    /// The installed map with exactly these notes, wherever it came from
    /// </summary>
    internal static Map FindByNotes(IReadOnlyCollection<Map> library, string noteHash, double length)
    {
        if (string.IsNullOrEmpty(noteHash))
        {
            return null;
        }

        return library.FirstOrDefault(map =>
            Math.Abs(map.Length - length) < same_length_ms && string.Equals(libraryHash(map), noteHash, StringComparison.OrdinalIgnoreCase)
        );
    }

    private static string libraryHash(Map map)
    {
        string path = Path.Combine(MapUtil.ContentFolder(map), "objects.phxmo");

        try
        {
            DateTime modified = File.GetLastWriteTimeUtc(path);

            if (library_hashes.TryGetValue(path, out var known) && known.Modified == modified)
            {
                return known.Hash;
            }

            string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
            library_hashes[path] = (modified, hash);

            return hash;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<JsonDocument> getCommunity(string endpoint, Dictionary<string, string> query)
    {
        string parameters = string.Join('&', query.Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(api_timeout_seconds));
        using HttpResponseMessage response = await http.GetAsync(new Uri(community_url, $"{endpoint}?{parameters}"), timeout.Token);

        response.EnsureSuccessStatusCode();

        await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token);

        return await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
    }
}
