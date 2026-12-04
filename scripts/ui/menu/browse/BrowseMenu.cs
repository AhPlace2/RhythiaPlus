using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

/// <summary>
/// Browses and downloads maps and skin assets from rhythia.com
/// </summary>
public partial class BrowseMenu : Panel
{
    private const string api_url = "https://production.rhythia.com/api/";
    private const string online_skin_name = "online";

    private static readonly HttpClient http = createHttpClient();
    private static readonly SemaphoreSlim import_lock = new(1, 1);
    private static readonly string[] map_statuses = ["", "RANKED", "APPROVED", "QUALIFIED", "UNRANKED"];
    private static readonly string[] map_sorts = ["newest", "playCount", "likeRatio", "starRating", "length"];
    private static readonly string[] skin_types = ["colorset", "cursor", "border"];
    private static readonly string[] skin_sorts = ["newest", "downloads"];

    private enum BrowseTab
    {
        Maps,
        Skins,
    }

    private BrowseTab tab = BrowseTab.Maps;
    private int page = 1;
    private int totalPages = 1;
    private bool descending = true;
    private int requestVersion = 0;
    private bool loadedOnce = false;
    private readonly HashSet<string> downloaded = [];

    // Map files fetched for previews, kept so Download doesn't fetch them again
    private const int map_cache_size = 4;
    private const double preview_start = 0.4;
    private const double preview_seconds = 30;
    private readonly Dictionary<string, byte[]> mapFileCache = [];
    private readonly List<string> mapFileCacheOrder = [];
    private string previewId = null;
    private Button previewButton = null;
    private int previewVersion = 0;
    private int searchVersion = 0;

    private Button mapsTab;
    private Button skinsTab;
    private LineEdit search;
    private HBoxContainer mapOptions;
    private HBoxContainer skinOptions;
    private OptionButton mapStatus;
    private OptionButton mapSort;
    private CheckBox showExplicit;
    private OptionButton skinType;
    private OptionButton skinSort;
    private Button order;
    private VBoxContainer results;
    private ScrollContainer scroll;
    private Label info;
    private Button previous;
    private Button next;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 32);
        margin.AddThemeConstantOverride("margin_right", 32);
        margin.AddThemeConstantOverride("margin_top", 80);
        // Leave room for the 72px jukebox bar at the bottom of the main menu, which would cover the page buttons
        margin.AddThemeConstantOverride("margin_bottom", 88);
        AddChild(margin);

        var container = new PanelContainer();
        container.AddThemeStyleboxOverride("panel", panelStyle(0.75f, 12));
        margin.AddChild(container);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 8);
        container.AddChild(layout);

        // Tabs and search

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        layout.AddChild(header);

        mapsTab = button("Maps", () => selectTab(BrowseTab.Maps));
        mapsTab.ToggleMode = true;
        skinsTab = button("Skins", () => selectTab(BrowseTab.Skins));
        skinsTab.ToggleMode = true;
        header.AddChild(mapsTab);
        header.AddChild(skinsTab);

        search = new LineEdit { PlaceholderText = "Search rhythia.com", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        search.TextSubmitted += _ => refresh(true);
        search.TextChanged += _ => searchAfterTyping();
        search.ClearButtonEnabled = true;
        header.AddChild(search);

        mapOptions = new HBoxContainer();
        mapOptions.AddThemeConstantOverride("separation", 6);
        header.AddChild(mapOptions);

        mapStatus = optionButton(["All statuses", "Ranked", "Approved", "Qualified", "Unranked"]);
        mapSort = optionButton(["Newest", "Most played", "Most liked", "Star rating", "Length"]);
        showExplicit = new CheckBox
        {
            Text = "Explicit",
            FocusMode = FocusModeEnum.None,
            TooltipText = "Show maps marked as explicit",
        };
        showExplicit.Toggled += _ => refresh(true);
        mapOptions.AddChild(mapStatus);
        mapOptions.AddChild(mapSort);
        mapOptions.AddChild(showExplicit);

        skinOptions = new HBoxContainer { Visible = false };
        skinOptions.AddThemeConstantOverride("separation", 6);
        header.AddChild(skinOptions);

        skinType = optionButton(["Colorsets", "Cursors", "Borders"]);
        skinSort = optionButton(["Newest", "Most downloaded"]);
        skinOptions.AddChild(skinType);
        skinOptions.AddChild(skinSort);

        order = button("Descending", toggleOrder);
        header.AddChild(order);
        header.AddChild(button("Search", () => refresh(true)));

        // Results

        scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        layout.AddChild(scroll);

        results = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        results.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(results);

        // Footer

        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        footer.AddThemeConstantOverride("separation", 12);
        layout.AddChild(footer);

        previous = button("< Previous", () => changePage(-1));
        info = new Label { AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        next = button("Next >", () => changePage(1));
        footer.AddChild(previous);
        footer.AddChild(info);
        footer.AddChild(next);

        mapStatus.ItemSelected += _ => refresh(true);
        mapSort.ItemSelected += _ => refresh(true);
        skinType.ItemSelected += _ => refresh(true);
        skinSort.ItemSelected += _ => refresh(true);

        selectTab(BrowseTab.Maps, false);

        SoundManager.PreviewStopped += onPreviewStopped;
        TreeExiting += () => SoundManager.PreviewStopped -= onPreviewStopped;

        VisibilityChanged += () =>
        {
            if (!Visible)
            {
                stopPreview();
            }

            if (Visible && !loadedOnce)
            {
                loadedOnce = true;
                refresh(true);
            }
        };
    }

    private void selectTab(BrowseTab newTab, bool load = true)
    {
        tab = newTab;
        mapsTab.SetPressedNoSignal(tab == BrowseTab.Maps);
        skinsTab.SetPressedNoSignal(tab == BrowseTab.Skins);

        // The theme draws pressed and normal toggle buttons the same, so dim the inactive tab
        mapsTab.Modulate = new(1, 1, 1, tab == BrowseTab.Maps ? 1 : 0.5f);
        skinsTab.Modulate = new(1, 1, 1, tab == BrowseTab.Skins ? 1 : 0.5f);
        mapOptions.Visible = tab == BrowseTab.Maps;
        skinOptions.Visible = tab == BrowseTab.Skins;

        if (load)
        {
            refresh(true);
        }
    }

    /// <summary>
    /// Searches once typing pauses, so results follow the search box without pressing Enter
    /// </summary>
    private async void searchAfterTyping()
    {
        int version = ++searchVersion;

        await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);

        if (version == searchVersion && IsInstanceValid(this) && Visible)
        {
            refresh(true);
        }
    }

    private void toggleOrder()
    {
        descending = !descending;
        order.Text = descending ? "Descending" : "Ascending";
        refresh(true);
    }

    private void changePage(int step)
    {
        int target = Math.Clamp(page + step, 1, Math.Max(1, totalPages));

        if (target != page)
        {
            page = target;
            refresh(false);
        }
    }

    private async void refresh(bool resetPage)
    {
        if (resetPage)
        {
            page = 1;
        }

        int version = ++requestVersion;

        stopPreview();
        clearResults();
        info.Text = "Loading...";
        previous.Disabled = true;
        next.Disabled = true;

        try
        {
            if (tab == BrowseTab.Maps)
            {
                await loadMaps(version);
            }
            else
            {
                await loadSkins(version);
            }
        }
        catch (Exception exception)
        {
            if (version != requestVersion)
            {
                return;
            }

            Logger.Log($"Browse request failed: {exception.Message}", true);
            info.Text = "Could not reach rhythia.com";
            return;
        }

        if (version != requestVersion)
        {
            return;
        }

        info.Text = string.Format(CultureInfo.InvariantCulture, "Page {0} / {1}", page, Math.Max(1, totalPages));
        previous.Disabled = page <= 1;
        next.Disabled = page >= totalPages;
        scroll.ScrollVertical = 0;
    }

    #region Maps

    private async Task loadMaps(int version)
    {
        var body = new Dictionary<string, object>
        {
            ["session"] = "",
            ["page"] = page,
            ["textFilter"] = search.Text.Trim(),
            ["authorFilter"] = "",
            ["tagsFilter"] = "",
            ["minStars"] = 0,
            ["maxStars"] = 100,
            ["status"] = map_statuses[Math.Max(0, mapStatus.Selected)],
            ["sort"] = map_sorts[Math.Max(0, mapSort.Selected)],
            ["sortDirection"] = descending ? "desc" : "asc",
            ["showExplicit"] = showExplicit.ButtonPressed,
        };

        using JsonDocument document = await post("getBeatmaps", body);

        if (version != requestVersion)
        {
            return;
        }

        JsonElement root = document.RootElement;
        int total = getInt(root, "total");
        int perPage = Math.Max(1, getInt(root, "viewPerPage", 50));
        totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)perPage));

        if (!root.TryGetProperty("beatmaps", out JsonElement beatmaps) || beatmaps.ValueKind != JsonValueKind.Array || beatmaps.GetArrayLength() == 0)
        {
            results.AddChild(new Label { Text = "No maps found" });
            return;
        }

        foreach (JsonElement beatmap in beatmaps.EnumerateArray())
        {
            results.AddChild(mapRow(beatmap));
        }
    }

    private Control mapRow(JsonElement beatmap)
    {
        string id = getString(beatmap, "id");
        string title = clean(getString(beatmap, "title"));
        string owner = clean(getString(beatmap, "ownerUsername"));
        string file = getString(beatmap, "beatmapFile");
        string status = getString(beatmap, "status");
        bool isExplicit = getBool(beatmap, "explicit");
        double stars = getDouble(beatmap, "starRating");
        int difficulty = Math.Clamp(getInt(beatmap, "difficulty"), 0, Constants.DIFFICULTIES.Length - 1);
        double length = getDouble(beatmap, "length");
        int plays = getInt(beatmap, "playcount");

        string cover = getString(beatmap, "image");

        if (beatmap.TryGetProperty("previewImage", out JsonElement preview) && preview.ValueKind == JsonValueKind.Object)
        {
            cover = getString(preview, "small") is string small && small != "" ? small : cover;
        }

        var details = new StringBuilder();
        details.Append("by ").Append(owner);
        details.Append("  •  ").Append(stars.ToString("0.00", CultureInfo.InvariantCulture)).Append('*');
        details.Append("  •  ").Append(util.String.FormatTime(length / 1000));
        details.Append("  •  ").Append(status == "" ? "UNRANKED" : status);
        details.Append("  •  ").Append(plays.ToString(CultureInfo.InvariantCulture)).Append(" plays");

        if (isExplicit)
        {
            details.Append("  •  EXPLICIT");
        }

        var row = rowContainer(out HBoxContainer content);

        var image = coverRect();
        content.AddChild(image);
        loadImage(image, cover);

        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        var titleLabel = label(title, 17);
        titleLabel.AddThemeColorOverride("font_color", Constants.DIFFICULTY_COLORS[difficulty]);
        text.AddChild(titleLabel);
        text.AddChild(label(details.ToString(), 13, 0.7f));
        content.AddChild(text);

        var listen = button(preview_label, null);
        listen.Name = "Preview";
        listen.TooltipText = "Listen to the song before downloading";
        listen.CustomMinimumSize = new(96, 0);
        listen.Disabled = string.IsNullOrEmpty(file);
        listen.Pressed += () => togglePreview(id, file, listen);
        content.AddChild(listen);

        bool inLibrary = isInLibrary(title, owner);
        string downloadText =
            downloaded.Contains($"map:{id}") ? "Downloaded"
            : inLibrary ? "In library"
            : "Download";

        var download = button(downloadText, null);
        download.Name = "Download";
        download.CustomMinimumSize = new(110, 0);
        download.Disabled = downloadText != "Download" || string.IsNullOrEmpty(file);

        if (inLibrary)
        {
            download.TooltipText = "A map with this title and mapper is already installed";
        }
        download.Pressed += () => downloadMap(id, file, isExplicit, title, download);
        content.AddChild(download);

        return row;
    }

    private async void downloadMap(string id, string url, bool isExplicit, string title, Button button)
    {
        button.Disabled = true;
        button.Text = "Downloading...";

        string path = null;

        try
        {
            Uri uri = checkedUri(url);
            string extension = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();

            if (extension is not (".sspm" or ".rhm" or ".phxm"))
            {
                throw new InvalidOperationException($"Unsupported map format {extension}");
            }

            byte[] data = await getMapFile(id, uri);
            path = await writeTempMapFile(id, extension, data);

            button.Text = "Importing...";

            await import_lock.WaitAsync();

            try
            {
                string importPath = path;
                Map map =
                    await Task.Run(() => decodeDownloadedMap(importPath, isExplicit))
                    ?? throw new InvalidOperationException("Map file could not be read");
                MapCache.Load(false);
                MapList.Instance?.UpdateMaps();
                SoundManager.UpdateJukeboxQueue();
            }
            finally
            {
                import_lock.Release();
            }

            downloaded.Add($"map:{id}");
            button.Text = "Downloaded";
            _ = ToastNotification.Notify(string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Downloaded {0}"), title), 0, true, false);
        }
        catch (Exception exception)
        {
            Logger.Log($"Map download failed: {exception.Message}", true);
            button.Disabled = false;
            button.Text = "Retry";
            _ = ToastNotification.Notify(string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Could not download {0}"), title), 2, true, false);
        }
        finally
        {
            deleteFile(path);
        }
    }

    private const string preview_label = "▶ Preview";
    private const string stop_label = "■ Stop";

    private async void togglePreview(string id, string url, Button button)
    {
        if (previewId == id)
        {
            stopPreview();
            return;
        }

        stopPreview();

        int version = ++previewVersion;
        previewId = id;
        previewButton = button;
        button.Text = "Loading...";
        button.Disabled = true;

        string path = null;

        try
        {
            Uri uri = checkedUri(url);
            string extension = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();

            if (extension is not (".sspm" or ".rhm" or ".phxm"))
            {
                throw new InvalidOperationException($"Unsupported map format {extension}");
            }

            byte[] data = await getMapFile(id, uri);
            path = await writeTempMapFile($"preview-{id}", extension, data);

            string decodePath = path;
            byte[] audio = await Task.Run(() => MapParser.Decode(decodePath)?.AudioBuffer);

            if (version != previewVersion || !IsInstanceValid(button))
            {
                return;
            }

            if (audio == null || audio.Length < 4)
            {
                throw new InvalidOperationException("Map has no audio");
            }

            AudioStream stream = util.Audio.LoadStream(audio);
            SoundManager.PlayPreview(stream, stream.GetLength() * preview_start);

            button.Text = stop_label;
            button.Disabled = false;

            await ToSignal(GetTree().CreateTimer(preview_seconds), SceneTreeTimer.SignalName.Timeout);

            if (version == previewVersion)
            {
                stopPreview();
            }
        }
        catch (Exception exception)
        {
            Logger.Log($"Map preview failed: {exception.Message}", true);

            if (version == previewVersion)
            {
                previewId = null;
                previewButton = null;
            }

            if (IsInstanceValid(button))
            {
                button.Text = preview_label;
                button.Disabled = false;
            }

            _ = ToastNotification.Notify("Could not load the preview", 2);
        }
        finally
        {
            deleteFile(path);
        }
    }

    private void stopPreview()
    {
        previewVersion++;

        if (previewId != null)
        {
            SoundManager.StopPreview();
        }

        onPreviewStopped();
    }

    private void onPreviewStopped()
    {
        if (previewButton != null && IsInstanceValid(previewButton))
        {
            previewButton.Text = preview_label;
            previewButton.Disabled = false;
        }

        previewId = null;
        previewButton = null;
    }

    /// <summary>
    /// Downloads a map file, or returns it from the preview cache
    /// </summary>
    private async Task<byte[]> getMapFile(string id, Uri uri)
    {
        if (mapFileCache.TryGetValue(id, out byte[] cached))
        {
            return cached;
        }

        byte[] data = await getBytes(uri);

        mapFileCache[id] = data;
        mapFileCacheOrder.Remove(id);
        mapFileCacheOrder.Add(id);

        while (mapFileCacheOrder.Count > map_cache_size)
        {
            mapFileCache.Remove(mapFileCacheOrder[0]);
            mapFileCacheOrder.RemoveAt(0);
        }

        return data;
    }

    private static async Task<string> writeTempMapFile(string name, string extension, byte[] data)
    {
        string directory = Path.Combine(Path.GetTempPath(), "rhythia-downloads");
        Directory.CreateDirectory(directory);

        string path = Path.Combine(directory, $"{sanitizeFileName(name)}{extension}");
        await File.WriteAllBytesAsync(path, data);

        return path;
    }

    private static void deleteFile(string path)
    {
        if (path == null)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// True when an installed map has the same title and is mapped by the same person
    /// </summary>
    private static bool isInLibrary(string title, string owner)
    {
        if (string.IsNullOrWhiteSpace(title) || MapManager.Maps == null)
        {
            return false;
        }

        return MapManager.Maps.Any(map =>
            string.Equals(map.PrettyTitle?.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase)
            && (
                string.IsNullOrEmpty(owner)
                || (map.Mappers ?? []).Any(mapper => string.Equals(mapper?.Trim(), owner.Trim(), StringComparison.OrdinalIgnoreCase))
            )
        );
    }

    private static Map decodeDownloadedMap(string path, bool isExplicit)
    {
        Map map = MapParser.Decode(path);

        if (map != null)
        {
            map.Explicit = isExplicit;
            MapParser.Encode(map);
        }

        return map;
    }

    #endregion

    #region Skins

    private async Task loadSkins(int version)
    {
        var body = new Dictionary<string, object>
        {
            ["assetType"] = skin_types[Math.Max(0, skinType.Selected)],
            ["page"] = page,
            ["itemsPerPage"] = 24,
            ["search"] = search.Text.Trim(),
            ["sort"] = skin_sorts[Math.Max(0, skinSort.Selected)],
            ["sortDirection"] = descending ? "desc" : "asc",
        };

        using JsonDocument document = await post("getSkinAssets", body);

        if (version != requestVersion)
        {
            return;
        }

        JsonElement root = document.RootElement;
        totalPages = Math.Max(1, getInt(root, "totalPages", 1));

        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array || assets.GetArrayLength() == 0)
        {
            results.AddChild(new Label { Text = "No assets found" });
            return;
        }

        foreach (JsonElement asset in assets.EnumerateArray())
        {
            results.AddChild(skinRow(asset));
        }
    }

    private Control skinRow(JsonElement asset)
    {
        string id = getString(asset, "id");
        string type = getString(asset, "assetType");
        string name = clean(getString(asset, "name"));
        string url = getString(asset, "url");
        int downloads = getInt(asset, "downloadCount");
        string owner =
            asset.TryGetProperty("owner", out JsonElement ownerElement) && ownerElement.ValueKind == JsonValueKind.Object
                ? clean(getString(ownerElement, "username"))
                : "";

        List<Color> colors = [];

        if (asset.TryGetProperty("colors", out JsonElement colorArray) && colorArray.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement color in colorArray.EnumerateArray())
            {
                if (color.ValueKind == JsonValueKind.String && Color.HtmlIsValid(color.GetString()))
                {
                    colors.Add(Color.FromHtml(color.GetString()));
                }
            }
        }

        var row = rowContainer(out HBoxContainer content);

        if (type == "colorset")
        {
            var swatches = new HBoxContainer { CustomMinimumSize = new(64, 64), Alignment = BoxContainer.AlignmentMode.Center };
            swatches.AddThemeConstantOverride("separation", 2);

            foreach (Color color in colors.Take(8))
            {
                swatches.AddChild(new ColorRect { Color = color, CustomMinimumSize = new(12, 40) });
            }

            content.AddChild(swatches);
        }
        else
        {
            var image = coverRect();
            image.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
            content.AddChild(image);
            loadImage(image, url);
        }

        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        text.AddChild(label(name, 17));
        text.AddChild(
            label(
                string.Format(CultureInfo.InvariantCulture, "{0}by {1}  •  {2} downloads", type.ToUpperInvariant() + "  •  ", owner, downloads),
                13,
                0.7f
            )
        );
        content.AddChild(text);

        string key = $"skin:{id}";
        var install = button(downloaded.Contains(key) ? "Installed" : "Install", null);
        install.TooltipText =
            type == "colorset"
                ? "Saves the colorset and selects it"
                : $"Applies it to the \"{online_skin_name}\" skin (a copy of your current skin) and selects that skin";
        install.Disabled = downloaded.Contains(key) || string.IsNullOrEmpty(url);
        install.Pressed += () => installSkinAsset(key, type, name, url, colors, install);
        content.AddChild(install);

        return row;
    }

    private async void installSkinAsset(string key, string type, string name, string url, List<Color> colors, Button button)
    {
        button.Disabled = true;
        button.Text = "Installing...";

        try
        {
            var settings = SettingsManager.Instance.Settings;

            if (type == "colorset")
            {
                if (colors.Count == 0)
                {
                    string text = Encoding.UTF8.GetString(await getBytes(checkedUri(url)));
                    colors =
                    [
                        .. text.ReplaceLineEndings(",")
                            .Split(',')
                            .Select(entry => entry.Trim())
                            .Where(entry => Color.HtmlIsValid(entry))
                            .Select(entry => Color.FromHtml(entry)),
                    ];
                }

                if (colors.Count == 0)
                {
                    throw new InvalidOperationException("Colorset has no colors");
                }

                string fileName = sanitizeFileName(name);
                string directory = $"{Constants.USER_FOLDER}/colorsets";
                Directory.CreateDirectory(directory);
                File.WriteAllText($"{directory}/{fileName}.txt", string.Join(",", colors.Select(color => color.ToHtml(false))));

                if (!settings.NoteColors.List.Values.Contains(fileName))
                {
                    settings.NoteColors.List.Values.Add(fileName);
                    SettingsMenu.Instance?.RefreshList(settings.NoteColors);
                }

                if (settings.NoteColors.Value == fileName)
                {
                    SkinManager.Load();
                }
                else
                {
                    settings.NoteColors.Value = fileName;
                }
            }
            else
            {
                string target = type switch
                {
                    "cursor" => "game/cursor.png",
                    "border" => "game/grid.png",
                    _ => throw new InvalidOperationException($"Unsupported asset type {type}"),
                };

                byte[] data = await getBytes(checkedUri(url));
                Image image = util.Misc.LoadImageFromBuffer(data) ?? throw new InvalidOperationException("Not an image");

                string skinDirectory = ensureOnlineSkin();
                string targetPath = $"{skinDirectory}/{target}";

                Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                image.SavePng(targetPath);

                if (!settings.Skin.List.Values.Contains(online_skin_name))
                {
                    settings.Skin.List.Values.Add(online_skin_name);
                    SettingsMenu.Instance?.RefreshList(settings.Skin);
                }

                if (settings.Skin.Value == online_skin_name)
                {
                    SkinManager.Load();
                }
                else
                {
                    settings.Skin.Value = online_skin_name;
                }
            }

            downloaded.Add(key);
            button.Text = "Installed";
            _ = ToastNotification.Notify(string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Installed {0}"), name), 0, true, false);
        }
        catch (Exception exception)
        {
            Logger.Log($"Skin asset install failed: {exception.Message}", true);
            button.Disabled = false;
            button.Text = "Retry";
            _ = ToastNotification.Notify(string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Could not install {0}"), name), 2, true, false);
        }
    }

    /// <summary>
    /// Creates the "online" skin as a copy of the selected skin so downloaded assets never overwrite the user's own skins
    /// </summary>
    private static string ensureOnlineSkin()
    {
        string skins = $"{Constants.USER_FOLDER}/skins";
        string target = $"{skins}/{online_skin_name}";

        if (Directory.Exists(target))
        {
            return target;
        }

        string current = SettingsManager.Instance.Settings.Skin.Value;
        string source = Directory.Exists($"{skins}/{current}") ? $"{skins}/{current}" : $"{skins}/default";

        copyDirectory(source, target);

        return target;
    }

    private static void copyDirectory(string source, string destination)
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
            copyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    #endregion

    #region Helpers

    private static HttpClient createHttpClient()
    {
        // Redirects are followed manually so every hop is checked against the host allowlist
        var client = new HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RhythiaClient/1.0");

        return client;
    }

    private static async Task<JsonDocument> post(string endpoint, Dictionary<string, object> body)
    {
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await http.PostAsync(api_url + endpoint, content);

        response.EnsureSuccessStatusCode();

        await using Stream stream = await response.Content.ReadAsStreamAsync();

        return await JsonDocument.ParseAsync(stream);
    }

    private static Uri checkedUri(string url) => checkedUri(new Uri(url));

    /// <summary>
    /// Only allows https downloads from rhythia.com or its subdomains (exact host match, no lookalike domains)
    /// </summary>
    private static Uri checkedUri(Uri uri)
    {
        string host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();

        if (uri.Scheme != Uri.UriSchemeHttps || !(host == "rhythia.com" || host.EndsWith(".rhythia.com", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Unexpected download host");
        }

        return uri;
    }

    private static async Task<byte[]> getBytes(Uri uri)
    {
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            using HttpResponseMessage response = await http.GetAsync(checkedUri(uri));
            int status = (int)response.StatusCode;

            if (status is >= 300 and < 400 && response.Headers.Location != null)
            {
                uri = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(uri, response.Headers.Location);
                continue;
            }

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadAsByteArrayAsync();
        }

        throw new InvalidOperationException("Too many redirects");
    }

    private static async void loadImage(TextureRect target, string url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return;
        }

        try
        {
            byte[] data = await getBytes(checkedUri(url));

            if (!IsInstanceValid(target))
            {
                return;
            }

            Image image = util.Misc.LoadImageFromBuffer(data);

            if (image != null)
            {
                target.Texture = ImageTexture.CreateFromImage(image);
            }
        }
        catch (Exception)
        {
            // Covers are optional
        }
    }

    private void clearResults()
    {
        foreach (Node child in results.GetChildren())
        {
            child.QueueFree();
        }
    }

    private static string clean(string text) => util.String.SanitizeControlCharacters(text ?? "");

    private static string sanitizeFileName(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid.ToString(), "");
        }

        name = name.Trim().Trim('.');

        return name == "" ? "download" : name;
    }

    private static string getString(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => "",
            }
            : "";

    private static int getInt(JsonElement element, string property, int fallback = 0) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int result)
            ? result
            : fallback;

    private static double getDouble(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;

    private static bool getBool(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    private static StyleBoxFlat panelStyle(float alpha, int margin) =>
        new()
        {
            BgColor = new(0, 0, 0, alpha),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = margin,
            ContentMarginRight = margin,
            ContentMarginTop = margin,
            ContentMarginBottom = margin,
        };

    private static PanelContainer rowContainer(out HBoxContainer content)
    {
        var row = new PanelContainer();
        row.AddThemeStyleboxOverride("panel", panelStyle(0.35f, 6));

        content = new HBoxContainer();
        content.AddThemeConstantOverride("separation", 12);
        row.AddChild(content);

        return row;
    }

    private static TextureRect coverRect() =>
        new()
        {
            CustomMinimumSize = new(64, 64),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Texture = Map.DefaultCover,
        };

    private static Label label(string text, int size, float alpha = 1)
    {
        var label = new Label
        {
            Text = text,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            Modulate = new(1, 1, 1, alpha),
        };
        label.AddThemeFontSizeOverride("font_size", size);

        return label;
    }

    private static Button button(string text, Action pressed)
    {
        var button = new Button
        {
            Text = text,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };

        if (pressed != null)
        {
            button.Pressed += pressed;
        }

        return button;
    }

    private static OptionButton optionButton(string[] items)
    {
        var option = new OptionButton { FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };

        foreach (string item in items)
        {
            option.AddItem(item);
        }

        option.Select(0);

        return option;
    }

    #endregion
}
