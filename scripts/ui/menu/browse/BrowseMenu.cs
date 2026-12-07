using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

/// <summary>
/// Browses and downloads maps and skin assets from rhythia.com, and maps from the Community server.
/// Maps are cards in a grid on the left with smooth, endless scrolling; the selected map's details, song preview and
/// download are on the right.
/// </summary>
public partial class BrowseMenu : Panel
{
    private const string api_url = "https://production.rhythia.com/api/";
    private const string online_skin_name = "online";

    private static readonly HttpClient http = createHttpClient();
    private static readonly SemaphoreSlim import_lock = new(1, 1);
    private static readonly string[] map_statuses = ["", "RANKED", "APPROVED", "QUALIFIED", "UNRANKED"];
    private static readonly string[] map_sorts = ["newest", "playCount", "likeRatio", "starRating", "length"];
    private static readonly string[] skin_types = ["rhs", "cursor", "note", "border", "colorset"];

    // Star ranges of the difficulty filter, the same as on rhythia.com
    private static readonly (double Min, double Max)[] star_ranges = [(0, 100), (0, 3), (3, 5), (5, 7), (7, 100)];
    private static readonly Regex id_in_name = new(@"(^|__)(?<id>[0-9]+)(-[0-9]+)?$", RegexOptions.CultureInvariant);
    private static readonly string[] skin_sorts = ["newest", "downloads"];

    // Scrolling feels like the Play menu's map list: the wheel adds momentum that eases out
    private const float scroll_step = 1500;
    private const float scroll_friction = 20;
    private const float scroll_smoothing = 12;

    // Maps are shown in as many columns as fit
    private const float min_card_width = 400;
    private const int card_separation = 10;

    // Covers load for the visible cards and this far around them: the Community server limits how much can be requested
    private const float load_covers_distance = 400;

    // The next page loads when the list is scrolled to within this distance of its end
    private const float load_more_distance = 800;

    // A page that failed to load is tried again after this long, doubling with every failure in a row
    private const int retry_seconds = 5;
    private const int max_retry_seconds = 60;

    private const int api_timeout_seconds = 60;
    private const int connect_timeout_seconds = 30;
    private const int stall_timeout_seconds = 30;
    private const long max_download_bytes = 1L << 30;

    // Map files fetched for previews, kept so Download doesn't fetch them again
    private const int map_cache_size = 6;

    // Map formats round or measure the length slightly differently
    private const double same_length_ms = 1000;

    private const double preview_start = 0.4;
    private const double preview_seconds = 30;

    private const string preview_label = "▶ Preview";
    private const string stop_label = "■ Stop preview";
    private const string open_label = "▶ Open in Play";

    private enum BrowseTab
    {
        Maps,
        Skins,
    }

    private BrowseTab tab = BrowseTab.Maps;
    private MapSource sources = MapSource.Rhythia;
    private List<BrowseFeed> feeds = [];
    private int duplicates = 0;
    private bool descending = true;
    private int requestVersion = 0;
    private bool loadedOnce = false;
    private readonly HashSet<string> installedSkinAssets = [];
    private readonly Dictionary<string, string> downloadStatus = [];
    private readonly Dictionary<string, byte[]> mapFileCache = [];
    private readonly List<string> mapFileCacheOrder = [];
    private readonly Dictionary<string, Task<byte[]>> mapFileDownloads = [];
    private readonly List<OnlineMap> listedMaps = [];
    private int searchVersion = 0;

    private OnlineMap selected;
    private OnlineMap previewMap;
    private int previewVersion = 0;
    private int previewFileCounter = 0;
    private int detailsVersion = 0;

    private double scrollPosition = 0;
    private double scrollTarget = 0;
    private double scrollMomentum = 0;
    private int appliedScroll = 0;

    private Button mapsTab;
    private Button skinsTab;
    private Button rhythiaSource;
    private Button communitySource;
    private LineEdit search;
    private HFlowContainer mapOptions;
    private HBoxContainer rhythiaOptions;
    private HBoxContainer communityOptions;
    private Label rhythiaLabel;
    private Label communityLabel;
    private HBoxContainer skinOptions;
    private OptionButton mapStatus;
    private OptionButton mapSort;
    private OptionButton mapStars;
    private CheckBox showExplicit;
    private OptionButton skinType;
    private OptionButton skinSort;
    private CheckBox usePackSettings;
    private Button order;
    private GridContainer results;
    private ScrollContainer scroll;
    private Label info;

    private PanelContainer details;
    private Label detailsEmpty;
    private VBoxContainer detailsContent;
    private TextureRect detailsCover;
    private Label detailsTitle;
    private Label detailsMapper;
    private GridContainer detailsStats;
    private Button previewButton;
    private Label previewStatus;
    private Godot.ProgressBar previewProgress;
    private Button downloadButton;
    private CheckBox autoPreview;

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
        // Leave room for the 72px jukebox bar at the bottom of the main menu
        margin.AddThemeConstantOverride("margin_bottom", 88);
        AddChild(margin);

        var layout = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        layout.AddThemeConstantOverride("separation", 8);
        margin.AddChild(layout);

        layout.AddChild(buildHeader());

        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", 12);
        layout.AddChild(body);

        body.AddChild(buildList());
        body.AddChild(buildDetails());

        applySource();
        selectTab(BrowseTab.Maps, false);

        // Also covers switching to a settings profile with other sources
        SettingsManager.Instance.Settings.BrowseSource.Updated += _ => applySource();

        // Scenes are cached: the menu leaves the tree for every song and comes back, but _Ready runs only once
        SoundManager.PreviewStopped += onPreviewStopped;
        TreeEntered += () => SoundManager.PreviewStopped += onPreviewStopped;
        MapManager.MapDeleted += onMapDeleted;
        TreeExiting += () =>
        {
            SoundManager.PreviewStopped -= onPreviewStopped;

            // Cancel a preview still downloading or decoding; SoundManager stops a playing one outside the menu
            previewVersion++;
            previewMap = null;
            updatePreviewUi();
        };

        VisibilityChanged += () =>
        {
            if (!Visible)
            {
                stopPreview();
            }

            if (Visible && !loadedOnce)
            {
                loadedOnce = true;
                refresh();
            }
        };
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
        {
            return;
        }

        updateScroll(delta);
        updateColumns();
        listWaitingMaps();
        loadMoreIfNeeded();
        loadVisibleCovers();
        updatePreviewProgress();
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { Pressed: true } mouse || !IsVisibleInTree())
        {
            return;
        }

        if (mouse.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown) || mouse.CtrlPressed || mouse.ShiftPressed || mouse.AltPressed)
        {
            return;
        }

        // Only when the wheel is over the list, never over popups or menus drawn on top of it
        Control hovered = GetViewport().GuiGetHoveredControl();

        if (hovered == null || (hovered != scroll && !scroll.IsAncestorOf(hovered)))
        {
            return;
        }

        float factor = mouse.Factor > 0 ? mouse.Factor : 1;
        scrollMomentum += (mouse.ButtonIndex == MouseButton.WheelDown ? 1 : -1) * scroll_step * factor;
        GetViewport().SetInputAsHandled();
    }

    #region Layout

    private Control buildHeader()
    {
        var header = new VBoxContainer();
        header.AddThemeConstantOverride("separation", 6);

        var searchRow = optionRow();
        header.AddChild(searchRow);

        mapsTab = button("Maps", () => selectTab(BrowseTab.Maps));
        mapsTab.ToggleMode = true;
        skinsTab = button("Skins", () => selectTab(BrowseTab.Skins));
        skinsTab.ToggleMode = true;
        searchRow.AddChild(mapsTab);
        searchRow.AddChild(skinsTab);

        search = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        search.TextSubmitted += _ => refresh();
        search.TextChanged += _ => searchAfterTyping();
        search.ClearButtonEnabled = true;
        searchRow.AddChild(search);

        order = button("Descending", toggleOrder);
        searchRow.AddChild(order);
        searchRow.AddChild(button("Search", refresh));

        // With both sources on, the options can be wider than a small window
        mapOptions = new HFlowContainer();
        mapOptions.AddThemeConstantOverride("h_separation", 6);
        mapOptions.AddThemeConstantOverride("v_separation", 6);
        header.AddChild(mapOptions);

        rhythiaSource = sourceButton(MapSource.Rhythia, "Maps uploaded to rhythia.com, with star ratings and play counts");
        communitySource = sourceButton(MapSource.Community, $"Maps from the Rhythia community's own server ({community_host})");
        mapOptions.AddChild(rhythiaSource);
        mapOptions.AddChild(communitySource);

        mapSort = optionButton(["Newest", "Most played", "Most liked", "Difficulty", "Length"]);
        mapSort.Name = "Sort";
        mapOptions.AddChild(mapSort);
        mapOptions.AddChild(new VSeparator());

        rhythiaOptions = optionRow();
        rhythiaLabel = sourceLabel(MapSource.Rhythia);
        rhythiaOptions.AddChild(rhythiaLabel);
        mapOptions.AddChild(rhythiaOptions);

        mapStatus = optionButton(["All statuses", "Ranked", "Approved", "Qualified", "Unranked"]);
        mapStars = optionButton(["Any difficulty", "Beginner ★0–3", "Intermediate ★3–5", "Hard ★5–7", "Expert ★7+"]);
        mapStars.Name = "Difficulty";
        showExplicit = new CheckBox
        {
            Text = "Explicit",
            FocusMode = FocusModeEnum.None,
            TooltipText = "Show maps marked as explicit",
        };
        showExplicit.Toggled += _ => refresh();
        rhythiaOptions.AddChild(mapStatus);
        rhythiaOptions.AddChild(mapStars);
        rhythiaOptions.AddChild(showExplicit);

        communityOptions = buildCommunityOptions();
        communityLabel = sourceLabel(MapSource.Community);
        communityOptions.AddChild(communityLabel);
        communityOptions.MoveChild(communityLabel, 0);
        mapOptions.AddChild(communityOptions);

        skinOptions = optionRow();
        header.AddChild(skinOptions);

        skinType = optionButton(["Skins (.rhs)", "Cursors", "Notes", "Borders", "Colorsets"]);
        skinType.Name = "AssetType";
        skinSort = optionButton(["Newest", "Most downloaded"]);
        skinOptions.AddChild(skinType);
        skinOptions.AddChild(skinSort);

        usePackSettings = new CheckBox
        {
            Name = "UsePackSettings",
            Text = "Use pack settings",
            ButtonPressed = true,
            FocusMode = FocusModeEnum.None,
            TooltipText =
                "Also use a skin pack's settings (approach rate and distance, FOV, note and cursor size...).\n"
                + "They go into a new settings profile named after the pack, so your own profile stays as it is.",
        };
        skinOptions.AddChild(usePackSettings);

        mapStatus.ItemSelected += _ => refresh();
        mapSort.ItemSelected += _ => refresh();
        mapStars.ItemSelected += _ => refresh();
        skinType.ItemSelected += _ =>
        {
            usePackSettings.Visible = skin_types[Math.Max(0, skinType.Selected)] == "rhs";
            refresh();
        };
        skinSort.ItemSelected += _ => refresh();

        return header;
    }

    private Control buildList()
    {
        var container = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2.2f };
        container.AddThemeStyleboxOverride("panel", panelStyle(0.75f, 12));

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        container.AddChild(column);

        scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);

        results = new GridContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        results.AddThemeConstantOverride("h_separation", card_separation);
        results.AddThemeConstantOverride("v_separation", card_separation);
        scroll.AddChild(results);

        info = new Label
        {
            Name = "Status",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new(1, 1, 1, 0.7f),
        };
        column.AddChild(info);

        return container;
    }

    private Control buildDetails()
    {
        details = new PanelContainer { Name = "Details", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        details.AddThemeStyleboxOverride("panel", panelStyle(0.75f, 16));

        var column = new VBoxContainer();
        details.AddChild(column);

        detailsEmpty = wrappedLabel("Select a map to see its details and hear a preview. Double-click a map to download it.", 16, 0.6f);
        detailsEmpty.HorizontalAlignment = HorizontalAlignment.Center;
        detailsEmpty.SizeFlagsVertical = SizeFlags.ExpandFill;
        detailsEmpty.VerticalAlignment = VerticalAlignment.Center;
        column.AddChild(detailsEmpty);

        detailsContent = new VBoxContainer { Visible = false, SizeFlagsVertical = SizeFlags.ExpandFill };
        detailsContent.AddThemeConstantOverride("separation", 10);
        column.AddChild(detailsContent);

        detailsCover = new TextureRect
        {
            CustomMinimumSize = new(0, 200),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Texture = Map.DefaultCover,
            ClipContents = true,
        };
        detailsContent.AddChild(detailsCover);

        detailsTitle = wrappedLabel("", 20);
        detailsContent.AddChild(detailsTitle);

        detailsMapper = label("", 15, 0.75f);
        detailsContent.AddChild(detailsMapper);

        detailsStats = new GridContainer { Columns = 4 };
        detailsStats.AddThemeConstantOverride("h_separation", 16);
        detailsStats.AddThemeConstantOverride("v_separation", 4);
        detailsContent.AddChild(detailsStats);

        var previewRow = new HBoxContainer();
        previewRow.AddThemeConstantOverride("separation", 10);
        detailsContent.AddChild(previewRow);

        previewButton = button(preview_label, togglePreview);
        previewButton.Name = "Preview";
        previewButton.CustomMinimumSize = new(140, 36);
        previewButton.TooltipText = "Listen to the song before downloading";
        previewRow.AddChild(previewButton);

        var previewInfo = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        previewRow.AddChild(previewInfo);

        previewStatus = label("", 13, 0.7f);
        previewInfo.AddChild(previewStatus);

        previewProgress = new Godot.ProgressBar
        {
            ShowPercentage = false,
            CustomMinimumSize = new(0, 4),
            MaxValue = 1,
            Step = 0,
        };
        previewInfo.AddChild(previewProgress);

        downloadButton = button("Download", pressDownload);
        downloadButton.Name = "Download";
        downloadButton.CustomMinimumSize = new(0, 44);
        detailsContent.AddChild(downloadButton);

        autoPreview = new CheckBox
        {
            Name = "AutoPreview",
            Text = "Play previews when selecting a map",
            ButtonPressed = true,
            FocusMode = FocusModeEnum.None,
        };
        detailsContent.AddChild(autoPreview);

        return details;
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
        details.Visible = tab == BrowseTab.Maps;
        updateSearchHint();

        if (load)
        {
            refresh();
        }
    }

    private Button sourceButton(MapSource source, string tooltip)
    {
        Button toggle = button(MapSources.NameOf(source), () => toggleSource(source));
        toggle.Name = $"{source}Source";
        toggle.ToggleMode = true;
        toggle.TooltipText = $"{tooltip}.\nClick to turn it on or off. With both on, they are searched together.";

        return toggle;
    }

    private static Label sourceLabel(MapSource source)
    {
        Label name = label($"{MapSources.NameOf(source)}:", 14);
        name.ClipText = false;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        name.AddThemeColorOverride("font_color", MapSources.ColorOf(source));

        return name;
    }

    /// <summary>
    /// Turns a source on or off and saves it in the settings, which lists the maps
    /// </summary>
    private void toggleSource(MapSource source)
    {
        MapSource toggled = sources ^ source;

        if (toggled == MapSource.None)
        {
            _ = ToastNotification.Notify("At least one map source has to stay on");
            applySource();

            return;
        }

        SettingsManager.Instance.Settings.BrowseSource.Value = toggled.ToString();
    }

    private void applySource()
    {
        MapSource previous = sources;
        bool known = Enum.TryParse(SettingsManager.Instance.Settings.BrowseSource.Value, out MapSource saved);
        sources = known ? saved & (MapSource.Rhythia | MapSource.Community) : MapSource.None;

        if (sources == MapSource.None)
        {
            sources = MapSource.Rhythia;
        }

        bool rhythia = sources.HasFlag(MapSource.Rhythia);
        bool community = sources.HasFlag(MapSource.Community);

        showSourceState(rhythiaSource, MapSource.Rhythia, rhythia);
        showSourceState(communitySource, MapSource.Community, community);
        rhythiaOptions.Visible = rhythia;
        communityOptions.Visible = community;

        // With one source on, it is clear whose options they are
        rhythiaLabel.Visible = rhythia && community;
        communityLabel.Visible = rhythia && community;

        for (int i = 0; i < map_sorts.Length; i++)
        {
            bool missing = community && community_sorts[i] == null;
            mapSort.SetItemDisabled(i, missing);
            mapSort.SetItemTooltip(i, missing ? "Only rhythia.com can sort by this" : "");
        }

        if (mapSort.IsItemDisabled(mapSort.Selected))
        {
            mapSort.Select(0);
        }

        updateSearchHint();

        if (sources != previous && loadedOnce && tab == BrowseTab.Maps)
        {
            refresh();
        }
    }

    /// <summary>
    /// The theme draws pressed and normal toggle buttons the same, so the ones turned on get their source's color
    /// </summary>
    private static void showSourceState(Button toggle, MapSource source, bool on)
    {
        toggle.SetPressedNoSignal(on);
        toggle.Modulate = new(1, 1, 1, on ? 1 : 0.5f);

        foreach (string color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
        {
            toggle.AddThemeColorOverride(color, on ? MapSources.ColorOf(source) : Colors.White);
        }
    }

    private void updateSearchHint() =>
        search.PlaceholderText =
            tab == BrowseTab.Skins || sources == MapSource.Rhythia ? "Search rhythia.com"
            : sources == MapSource.Community ? "Search Community maps by title, artist or mapper"
            : "Search rhythia.com and Community";

    /// <summary>
    /// Fits as many columns of cards as the list is wide enough for; skins stay a list
    /// </summary>
    private void updateColumns()
    {
        int columns = tab == BrowseTab.Maps ? Math.Max(1, (int)((scroll.Size.X + card_separation) / (min_card_width + card_separation))) : 1;

        if (results.Columns != columns)
        {
            results.Columns = columns;
        }
    }

    #endregion

    #region Loading

    /// <summary>
    /// Searches once typing pauses, so results follow the search box without pressing Enter
    /// </summary>
    private async void searchAfterTyping()
    {
        int version = ++searchVersion;

        await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);

        if (version == searchVersion && IsInstanceValid(this) && Visible)
        {
            refresh();
        }
    }

    private void toggleOrder()
    {
        descending = !descending;
        order.Text = descending ? "Descending" : "Ascending";
        refresh();
    }

    /// <summary>
    /// Starts the list over from the first page
    /// </summary>
    private void refresh()
    {
        requestVersion++;
        duplicates = 0;
        clearResults();

        feeds =
            tab == BrowseTab.Skins
                ? [new() { Source = MapSource.Rhythia, Load = loadSkins }]
                :
                [
                    .. MapSources
                        .ALL.Where(source => sources.HasFlag(source))
                        .Select(source => new BrowseFeed { Source = source, Load = source == MapSource.Community ? loadCommunityMaps : loadMaps }),
                ];

        foreach (BrowseFeed feed in feeds)
        {
            loadPage(feed, requestVersion);
        }
    }

    /// <summary>
    /// Loads the next page of each server that ran out of maps near the end of the list, and failed pages again
    /// </summary>
    private void loadMoreIfNeeded()
    {
        ScrollBar bar = scroll.GetVScrollBar();
        bool nearEnd = bar.MaxValue - bar.Page - scrollPosition < load_more_distance;

        foreach (BrowseFeed feed in feeds)
        {
            if (feed.Loading || !feed.HasMore || feed.Waiting.Count > 0)
            {
                continue;
            }

            if (feed.FailedLoads > 0 ? Time.GetTicksMsec() >= feed.RetryAt : nearEnd)
            {
                loadPage(feed, requestVersion);
            }
        }
    }

    private async void loadPage(BrowseFeed feed, int version)
    {
        feed.Loading = true;
        feed.LoadingSince = Time.GetTicksMsec();
        updateInfo();

        try
        {
            await feed.Load(feed, version);

            if (version == requestVersion)
            {
                feed.Page++;
                feed.FailedLoads = 0;
            }
        }
        catch (Exception exception)
        {
            if (version == requestVersion)
            {
                Logger.Log($"Browse request to {MapSources.NameOf(feed.Source)} failed: {exception.Message}", true);

                // A server that says there were too many requests needs more than a few seconds
                int delay = exception is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }
                    ? max_retry_seconds
                    : Math.Min(max_retry_seconds, retry_seconds << Math.Min(feed.FailedLoads, 4));
                feed.FailedLoads++;
                feed.RetryAt = Time.GetTicksMsec() + (ulong)delay * 1000;
            }
        }
        finally
        {
            if (version == requestVersion)
            {
                feed.Loading = false;
                listLateMaps(feed);
                listWaitingMaps();
                updateInfo();
            }
        }
    }

    /// <summary>
    /// Adds loaded maps to the end of the list, as far as their order is certain
    /// </summary>
    private void listWaitingMaps()
    {
        bool added = false;
        bool byLength = sortsByLength();

        while (BrowseFeed.Next(feeds, listedMaps.LastOrDefault()?.Source, byLength, descending, Time.GetTicksMsec()) is BrowseFeed next)
        {
            foreach (BrowseFeed feed in feeds)
            {
                feed.Passed |= feed.Waiting.Count == 0 && feed.HasMore;
            }

            addMap(next.Waiting.Dequeue(), listedMaps.Count);
            added = true;
        }

        if (added)
        {
            updateInfo();
        }
    }

    /// <summary>
    /// Sorts the maps of a server that answered late into the list, unless it was scrolled and would jump
    /// </summary>
    private void listLateMaps(BrowseFeed feed)
    {
        if (!feed.Passed || feed.FailedLoads > 0)
        {
            return;
        }

        feed.Passed = false;

        if (scrollPosition >= MapCard.HEIGHT)
        {
            return;
        }

        bool byLength = sortsByLength();
        int place = 0;

        while ((place = feed.PlaceIn(listedMaps, place, byLength, descending)) >= 0)
        {
            addMap(feed.Waiting.Dequeue(), place);
        }
    }

    private bool sortsByLength() => map_sorts[Math.Max(0, mapSort.Selected)] == "length";

    private void updateInfo()
    {
        int shown = tab == BrowseTab.Maps ? listedMaps.Count : results.GetChildren().OfType<PanelContainer>().Count();
        string what = tab == BrowseTab.Maps ? "maps" : "assets";
        BrowseFeed[] failed = [.. feeds.Where(feed => feed.FailedLoads > 0)];
        BrowseFeed[] counted = [.. feeds.Where(feed => feed.Total >= 0)];
        string unreachable =
            $"Could not reach {string.Join(" and ", failed.Select(feed => feed.Source == MapSource.Community ? "the Community server" : "rhythia.com"))}, trying again soon";

        string text =
            failed.Length == feeds.Count ? unreachable
            : feeds.Any(feed => feed.Loading && feed.FailedLoads == 0) ? "Loading..."
            : shown == 0 ? $"No {what} found"
            : counted.Length > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0} of {1} {2}", shown, counted.Sum(feed => feed.Total) - duplicates, what)
            : string.Format(CultureInfo.InvariantCulture, "{0} {1}", shown, what);

        if (counted.Length > 1 && shown > 0 && text != "Loading...")
        {
            string each = string.Join(
                ", ",
                counted.Select(feed => string.Format(CultureInfo.InvariantCulture, "{0} on {1}", feed.Total, MapSources.NameOf(feed.Source)))
            );
            text += $" ({each})";
        }

        info.Text = failed.Length > 0 && failed.Length < feeds.Count ? $"{text}  •  {unreachable}" : text;
    }

    private void clearResults()
    {
        foreach (Node child in results.GetChildren())
        {
            child.QueueFree();
        }

        listedMaps.Clear();

        scrollPosition = 0;
        scrollTarget = 0;
        scrollMomentum = 0;
        appliedScroll = 0;
        scroll.ScrollVertical = 0;
    }

    /// <summary>
    /// Moves the list toward the scroll target, picking up scrollbar drags made in between
    /// </summary>
    private void updateScroll(double delta)
    {
        ScrollBar bar = scroll.GetVScrollBar();
        double max = Math.Max(0, bar.MaxValue - bar.Page);

        if (Math.Abs(scroll.ScrollVertical - appliedScroll) > 1)
        {
            scrollPosition = scroll.ScrollVertical;
            scrollTarget = scroll.ScrollVertical;
            scrollMomentum = 0;
        }

        scrollTarget = Math.Clamp(scrollTarget + scrollMomentum * delta, 0, max);
        scrollMomentum = Mathf.Lerp(scrollMomentum, 0, Math.Min(1, scroll_friction * delta));

        if ((scrollTarget <= 0 && scrollMomentum < 0) || (scrollTarget >= max && scrollMomentum > 0))
        {
            scrollMomentum = 0;
        }

        scrollPosition = Mathf.Lerp(scrollPosition, scrollTarget, Math.Min(1, scroll_smoothing * delta));
        appliedScroll = (int)Math.Round(scrollPosition);
        scroll.ScrollVertical = appliedScroll;
    }

    #endregion

    #region Maps

    private async Task loadMaps(BrowseFeed feed, int version)
    {
        var body = new Dictionary<string, object>
        {
            ["session"] = "",
            ["page"] = feed.Page + 1,
            ["textFilter"] = search.Text.Trim(),
            ["authorFilter"] = "",
            ["tagsFilter"] = "",
            ["minStars"] = star_ranges[Math.Max(0, mapStars.Selected)].Min,
            ["maxStars"] = star_ranges[Math.Max(0, mapStars.Selected)].Max,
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
        int perPage = Math.Max(1, getInt(root, "viewPerPage", 50));
        feed.Total = getInt(root, "total");
        feed.TotalPages = Math.Max(1, (int)Math.Ceiling(feed.Total / (double)perPage));

        if (!root.TryGetProperty("beatmaps", out JsonElement beatmaps) || beatmaps.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (JsonElement beatmap in beatmaps.EnumerateArray())
        {
            OnlineMap map = parseMap(beatmap);
            map.LibraryMap = findLibraryMap(map);
            feed.Waiting.Enqueue(map);
        }
    }

    private void addMap(OnlineMap map, int index)
    {
        // Maps uploaded while scrolling push earlier ones onto the next page
        if (listedMaps.Any(other => other.Id == map.Id))
        {
            return;
        }

        if (listedMaps.FirstOrDefault(other => SameUpload(map, other)) is OnlineMap same)
        {
            duplicates++;

            // Community can have more than one copy
            if (same.AlsoOn == MapSource.None)
            {
                same.AlsoOn = map.Source;
                same.Card.AddSource(map.Source);
            }

            return;
        }

        if (map.LibraryMap != null)
        {
            OnlineCovers.Remember(map.LibraryMap.Name, map.Image);
        }

        map.Card = MapCard.Create(map, feeds.Count > 1);
        map.Card.Selected += () => selectMap(map);
        map.Card.Activated += () => downloadOrOpen(map);
        map.Card.ActionPressed += () => pressCardAction(map);

        listedMaps.Insert(index, map);
        results.AddChild(map.Card);

        if (index < listedMaps.Count - 1)
        {
            results.MoveChild(map.Card, listedMaps[index + 1].Card.GetIndex());
        }

        updateCardState(map);
    }

    /// <summary>
    /// Whether two servers list the same map: the names of maps Community copied from rhythia.com end in their id there
    /// </summary>
    internal static bool SameUpload(OnlineMap map, OnlineMap other) =>
        map.Source != other.Source
        && rhythiaId(map.LibraryName) is string id
        && id == rhythiaId(other.LibraryName)
        && Math.Abs(map.Length - other.Length) < same_length_ms;

    /// <summary>
    /// Loads the covers of the cards on screen and close to it
    /// </summary>
    private void loadVisibleCovers()
    {
        if (tab != BrowseTab.Maps || listedMaps.Count == 0)
        {
            return;
        }

        int rowHeight = MapCard.HEIGHT + card_separation;
        int first = Math.Max(0, (int)((scroll.ScrollVertical - load_covers_distance) / rowHeight)) * results.Columns;
        int last = ((int)((scroll.ScrollVertical + scroll.Size.Y + load_covers_distance) / rowHeight) + 1) * results.Columns;

        for (int i = first; i < Math.Min(last, listedMaps.Count); i++)
        {
            MapCard card = listedMaps[i].Card;

            if (!card.CoverRequested)
            {
                card.CoverRequested = true;
                loadCover(card, listedMaps[i].Cover);
            }
        }
    }

    private static async void loadCover(MapCard card, string url)
    {
        Texture2D texture = await fetchImage(url);

        if (texture != null && IsInstanceValid(card))
        {
            card.SetCover(texture);
        }
    }

    private static OnlineMap parseMap(JsonElement beatmap)
    {
        string status = getString(beatmap, "status");

        var map = new OnlineMap
        {
            Source = MapSource.Rhythia,
            Id = getString(beatmap, "id"),
            Title = clean(getString(beatmap, "title")),
            Owner = clean(getString(beatmap, "ownerUsername")),
            File = getString(beatmap, "beatmapFile"),
            Status = status == "" ? "UNRANKED" : status,
            Explicit = getBool(beatmap, "explicit"),
            Stars = getDouble(beatmap, "starRating"),
            Difficulty = Math.Clamp(getInt(beatmap, "difficulty"), 0, Constants.DIFFICULTIES.Length - 1),
            Length = getDouble(beatmap, "length"),
            Plays = getInt(beatmap, "playcount"),
            Cover = getString(beatmap, "image"),
        };

        map.LibraryName = sanitizeFileName(map.Id);
        map.FirstMapper = map.Owner;
        map.DifficultyName = Constants.DIFFICULTIES[map.Difficulty];
        map.LargeCover = map.Cover;
        map.Image = map.Cover;

        if (beatmap.TryGetProperty("previewImage", out JsonElement preview) && preview.ValueKind == JsonValueKind.Object)
        {
            string small = getString(preview, "small");
            string medium = getString(preview, "medium");

            map.Cover = small != "" ? small : map.Cover;
            map.LargeCover = medium != "" ? medium : map.LargeCover;
        }

        if (
            DateTime.TryParse(
                getString(beatmap, "created_at"),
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

    private void updateCardState(OnlineMap map)
    {
        if (map.Card != null && IsInstanceValid(map.Card))
        {
            map.Card.SetState(downloadStatus.GetValueOrDefault(map.Id), map.LibraryMap != null);
            map.Card.SetSelected(map == selected);
        }
    }

    /// <summary>
    /// Updates a map's card and the card listed for the same id: refreshing the list during a download
    /// rebuilds the cards as new objects, which the download doesn't hold
    /// </summary>
    private void updateCardStates(OnlineMap map)
    {
        updateCardState(map);

        foreach (OnlineMap other in listedMaps)
        {
            if (other == map || other.Id != map.Id)
            {
                continue;
            }

            other.LibraryMap = map.LibraryMap ?? other.LibraryMap;
            updateCardState(other);
        }
    }

    private void pressCardAction(OnlineMap map)
    {
        if (map.LibraryMap != null)
        {
            confirmDelete(map.LibraryMap);
        }
        else
        {
            downloadMap(map);
        }
    }

    private static void confirmDelete(Map map)
    {
        var popup = new OptionPopup(
            util.I18n.Tr("Delete map?"),
            util.I18n.Tr("{0} will be removed from your library. Your scores on it are kept.", map.PrettyTitle),
            true
        );

        // The library is reloaded after imports, so look the map up again
        popup.AddOption(
            util.I18n.Tr("Delete"),
            Callable.From(() =>
            {
                MapManager.Delete(MapManager.Maps.FirstOrDefault(other => other.Name == map.Name) ?? map);
                closePopup(popup);
            })
        );
        popup.AddOption(util.I18n.Tr("Cancel"), Callable.From(() => closePopup(popup)));
        popup.Canceled += () => closePopup(popup);
        popup.Show();
    }

    /// <summary>
    /// Frees a popup once it has faded out
    /// </summary>
    private static void closePopup(OptionPopup popup)
    {
        SceneTreeTimer timer = popup.GetTree().CreateTimer(0.5);
        timer.Timeout += () =>
        {
            if (IsInstanceValid(popup))
            {
                popup.QueueFree();
            }
        };
    }

    private void onMapDeleted(Map deleted)
    {
        IEnumerable<OnlineMap> shown = selected == null ? listedMaps : listedMaps.Append(selected);

        foreach (OnlineMap map in shown.Where(map => map.LibraryMap?.Name == deleted.Name))
        {
            map.LibraryMap = null;
            updateCardState(map);
        }

        updateDownloadUi();
    }

    private void selectMap(OnlineMap map)
    {
        if (map == selected)
        {
            return;
        }

        OnlineMap previous = selected;
        selected = map;

        if (previous != null)
        {
            updateCardState(previous);
        }

        updateCardState(map);
        showDetails(map);

        if (autoPreview.ButtonPressed && hasPreview(map))
        {
            startPreview(map);
        }
        else if (previewMap != null)
        {
            stopPreview();
        }
    }

    private void showDetails(OnlineMap map)
    {
        int version = ++detailsVersion;

        detailsEmpty.Visible = false;
        detailsContent.Visible = true;

        detailsCover.Texture = map.Card?.Cover ?? Map.DefaultCover;
        loadImage(detailsCover, map.LargeCover, () => version == detailsVersion);

        detailsTitle.Text = map.Title;
        detailsTitle.AddThemeColorOverride("font_color", Constants.DIFFICULTY_COLORS[map.Difficulty]);
        detailsMapper.Text = $"by {map.Owner}";

        foreach (Node child in detailsStats.GetChildren())
        {
            child.QueueFree();
        }

        addStat("Difficulty", Constants.DIFFICULTIES[map.Difficulty]);

        if (map.Stars is double stars)
        {
            addStat("Stars", stars.ToString("0.00", CultureInfo.InvariantCulture));
        }

        addStat("Length", util.String.FormatTime(map.Length / 1000));

        if (map.Source == MapSource.Rhythia)
        {
            addStat("Status", map.Explicit ? $"{map.Status} • EXPLICIT" : map.Status);
        }

        if (map.Plays is int plays)
        {
            addStat("Plays", plays.ToString("N0", CultureInfo.InvariantCulture));
        }

        if (map.Notes is int notes)
        {
            addStat("Notes", notes.ToString("N0", CultureInfo.InvariantCulture));
        }

        addStat("Uploaded", map.Created is DateTime created ? timeAgo(created) : "-");
        addStat("Source", MapSources.NameOf(map.Source)).AddThemeColorOverride("font_color", MapSources.ColorOf(map.Source));

        if (map.AlsoOn != MapSource.None)
        {
            addStat("Also on", MapSources.NameOf(map.AlsoOn)).AddThemeColorOverride("font_color", MapSources.ColorOf(map.AlsoOn));
        }

        updatePreviewUi();
        updateDownloadUi();
    }

    private Label addStat(string name, string value)
    {
        // Clipped or trimmed labels have no minimum width, which a grid would shrink to nothing
        Label nameLabel = label(name, 13, 0.55f);
        Label valueLabel = label(value, 15);
        nameLabel.ClipText = false;
        nameLabel.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        valueLabel.ClipText = false;
        valueLabel.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;

        detailsStats.AddChild(nameLabel);
        detailsStats.AddChild(valueLabel);

        return valueLabel;
    }

    private void pressDownload()
    {
        if (selected != null)
        {
            downloadOrOpen(selected);
        }
    }

    private void downloadOrOpen(OnlineMap map)
    {
        if (map.LibraryMap != null)
        {
            openInPlay(map.LibraryMap);
        }
        else
        {
            downloadMap(map);
        }
    }

    private void updateDownloadUi()
    {
        if (selected == null)
        {
            return;
        }

        if (downloadStatus.TryGetValue(selected.Id, out string status))
        {
            downloadButton.Text = status;
            downloadButton.Disabled = true;
            downloadButton.TooltipText = "";
        }
        else if (selected.LibraryMap != null)
        {
            downloadButton.Text = open_label;
            downloadButton.Disabled = false;
            downloadButton.TooltipText = "This map is in your library. Opens it in the Play menu";
        }
        else
        {
            downloadButton.Text = "Download";
            downloadButton.Disabled = string.IsNullOrEmpty(selected.File);
            downloadButton.TooltipText = "Adds the map to your library";
        }
    }

    private async void downloadMap(OnlineMap map)
    {
        if (string.IsNullOrEmpty(map.File) || !downloadStatus.TryAdd(map.Id, "Downloading..."))
        {
            return;
        }

        updateCardStates(map);
        updateDownloadUi();

        string path = null;

        try
        {
            Uri uri = checkedUri(map.File);
            string extension = map.Source == MapSource.Community ? ".phxm" : mapExtension(uri);

            byte[] data = await getMapFile(map.Id, uri);

            downloadStatus[map.Id] = "Importing...";
            updateCardStates(map);
            updateDownloadUi();

            Map decoded;

            await import_lock.WaitAsync();

            try
            {
                // The map is named after this file. Community names come from the song, so another map can have the same one
                string name = map.Source == MapSource.Community ? freeMapName(map.LibraryName) : map.LibraryName;
                string importPath = path = await writeTempMapFile(name, extension, data);
                decoded =
                    await Task.Run(() => decodeDownloadedMap(importPath, map.Explicit))
                    ?? throw new InvalidOperationException("Map file could not be read");
            }
            finally
            {
                import_lock.Release();
            }

            // The map is saved. Reloading the library takes a moment, which would show in a song
            await SceneManager.MenuShown();

            MapCache.Load(false);
            MapList.Instance?.UpdateMaps();
            SoundManager.UpdateJukeboxQueue();

            map.LibraryMap = MapManager.Maps.FirstOrDefault(other => other.Name == decoded.Name) ?? findLibraryMap(map);
            OnlineCovers.Remember(map.LibraryMap?.Name ?? decoded.Name, map.Image);

            Map libraryMap = map.LibraryMap;
            string message = string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Downloaded {0}"), map.Title);

            _ = ToastNotification.Notify(
                libraryMap != null ? $"{message} - click to play" : message,
                0,
                true,
                false,
                libraryMap != null ? () => openInPlay(libraryMap) : null
            );
        }
        catch (Exception exception)
        {
            Logger.Log($"Map download failed: {exception.Message}", true);
            _ = ToastNotification.Notify(string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Could not download {0}"), map.Title), 2, true, false);
        }
        finally
        {
            downloadStatus.Remove(map.Id);
            deleteFile(path);
            updateCardStates(map);
            updateDownloadUi();
        }
    }

    /// <summary>
    /// Shows an installed map in the Play menu, selected and ready to play
    /// </summary>
    private static void openInPlay(Map map)
    {
        // The library is reloaded after imports, so look the map up again
        Map current = MapManager.Maps?.FirstOrDefault(other => other.Name == map.Name) ?? map;

        if (SceneManager.Scene is not MainMenu || MapList.Instance == null)
        {
            return;
        }

        MapList.Instance.Select(current, false);
    }

    private void togglePreview()
    {
        if (selected == null)
        {
            return;
        }

        if (previewMap == selected)
        {
            stopPreview();
        }
        else
        {
            startPreview(selected);
        }
    }

    private async void startPreview(OnlineMap map)
    {
        int version = ++previewVersion;
        previewMap = map;

        // Quiet the jukebox right away instead of letting it play on while the map downloads
        SoundManager.LoadingPreview();
        updatePreviewUi();

        string path = null;

        try
        {
            byte[] audio;

            if (map.Audio != "")
            {
                audio = await getMapFile($"{map.Id} audio", checkedUri(map.Audio));
            }
            else
            {
                Uri uri = checkedUri(map.File);
                string extension = mapExtension(uri);

                byte[] data = await getMapFile(map.Id, uri);

                // The menu leaves the tree when a game starts; the version is bumped then too
                if (version != previewVersion || !IsInsideTree())
                {
                    return;
                }

                // Unique per call: restarting a preview must not let the older call's cleanup delete this file
                path = await writeTempMapFile($"preview-{map.Id}-{++previewFileCounter}", extension, data);

                if (version != previewVersion || !IsInsideTree())
                {
                    return;
                }

                string decodePath = path;
                audio = await Task.Run(() => MapParser.Decode(decodePath)?.AudioBuffer);
            }

            if (version != previewVersion || !IsInsideTree())
            {
                return;
            }

            if (audio == null || audio.Length < 4)
            {
                throw new InvalidOperationException("Map has no audio");
            }

            AudioStream stream = util.Audio.LoadStream(audio);

            if (stream == null || stream.GetLength() <= 0)
            {
                throw new InvalidOperationException("Map audio can't be played");
            }

            SoundManager.PlayPreview(stream, stream.GetLength() * preview_start);
            updatePreviewUi();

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
                stopPreview();
                _ = ToastNotification.Notify("Could not load the preview", 2);
            }
        }
        finally
        {
            deleteFile(path);
        }
    }

    /// <summary>
    /// Previews never decode Community map files: decoding a .phxm adds it to the library
    /// </summary>
    private static bool hasPreview(OnlineMap map) => !string.IsNullOrEmpty(map.Source == MapSource.Community ? map.Audio : map.File);

    private void stopPreview()
    {
        if (previewMap != null)
        {
            // Raises PreviewStopped, which resets the preview state
            SoundManager.StopPreview();
        }

        onPreviewStopped();
    }

    private void onPreviewStopped()
    {
        previewVersion++;
        previewMap = null;
        updatePreviewUi();
    }

    private void updatePreviewUi()
    {
        if (selected == null || previewButton == null)
        {
            return;
        }

        bool active = previewMap == selected;
        bool playing = active && SoundManager.PreviewPlaying;

        previewButton.Text = active ? stop_label : preview_label;
        previewButton.Disabled = !hasPreview(selected);
        previewStatus.Text =
            playing ? "Playing preview"
            : active ? "Loading preview..."
            : "";
        previewProgress.Visible = active;
        previewProgress.Value = 0;
    }

    private void updatePreviewProgress()
    {
        if (previewMap == null || previewMap != selected || !SoundManager.PreviewPlaying)
        {
            return;
        }

        if (previewStatus.Text != "Playing preview")
        {
            updatePreviewUi();
        }

        AudioStream stream = SoundManager.PreviewPlayer.Stream;
        double start = (stream?.GetLength() ?? 0) * preview_start;
        previewProgress.Value = Math.Clamp((SoundManager.PreviewPlayer.GetPlaybackPosition() - start) / preview_seconds, 0, 1);
    }

    private static string mapExtension(Uri uri)
    {
        string extension = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();

        if (extension is not (".sspm" or ".rhm" or ".phxm"))
        {
            throw new InvalidOperationException($"Unsupported map format {extension}");
        }

        return extension;
    }

    /// <summary>
    /// Downloads a map file, or returns it from the preview cache. A preview and a download of the same map share one
    /// request: double-clicking a map starts both.
    /// </summary>
    private async Task<byte[]> getMapFile(string id, Uri uri)
    {
        if (mapFileCache.TryGetValue(id, out byte[] cached))
        {
            return cached;
        }

        if (mapFileDownloads.TryGetValue(id, out Task<byte[]> running))
        {
            return await running;
        }

        Task<byte[]> download = getBytes(uri);
        mapFileDownloads[id] = download;

        byte[] data;

        try
        {
            data = await download;
        }
        finally
        {
            mapFileDownloads.Remove(id);
        }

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

    private static Map findLibraryMap(OnlineMap map) =>
        FindLibraryMap(MapManager.Maps, map.LibraryName, map.Title, map.FirstMapper, map.Difficulty, map.Length);

    /// <summary>
    /// The installed copy of an online map. Maps downloaded in Browse are found by name or by their rhythia.com id; maps
    /// from elsewhere match by title, mapper, difficulty and length, as mappers upload several maps with the same title.
    /// </summary>
    internal static Map FindLibraryMap(IReadOnlyCollection<Map> library, string name, string title, string owner, int difficulty, double length)
    {
        // Mappers is not stored in the database, so maps loaded from the cache only carry CachedMappers
        static string[] libraryMappers(Map map) => map.Mappers is { Length: > 0 } mappers ? mappers : (map.CachedMappers ?? string.Empty).Split("_");

        bool sameLength(Map map) => Math.Abs(map.Length - length) < same_length_ms;

        if (library == null)
        {
            return null;
        }

        string id = rhythiaId(name);

        // Only a rhythia.com id is a map's own name. Community names come from the song, so another map can have the same one.
        bool sameMap(Map map) => name == id || (map.Difficulty == difficulty && sameLength(map));

        Map downloaded =
            (string.IsNullOrEmpty(name) ? null : library.FirstOrDefault(map => map.Name == name && sameMap(map)))
            ?? (id == null ? null : library.FirstOrDefault(map => rhythiaId(map.Name) == id && sameLength(map)));

        if (downloaded != null || string.IsNullOrWhiteSpace(title))
        {
            return downloaded;
        }

        // Two different ids are two different maps, even when everything else is the same
        return library.FirstOrDefault(map =>
            (id == null || rhythiaId(map.Name) == null)
            && map.Difficulty == difficulty
            && sameLength(map)
            && string.Equals(map.PrettyTitle?.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase)
            && (
                string.IsNullOrEmpty(owner)
                || libraryMappers(map).Any(mapper => string.Equals(mapper?.Trim(), owner.Trim(), StringComparison.OrdinalIgnoreCase))
            )
        );
    }

    /// <summary>
    /// The rhythia.com id in a map's name, or null. Maps downloaded from rhythia.com are named after it, and the Community
    /// server puts it at the end of the names of maps it has from there (mapper_-_song__1234).
    /// </summary>
    private static string rhythiaId(string name)
    {
        // Checked for every installed map, so skip most names quickly
        if (string.IsNullOrEmpty(name) || !char.IsAsciiDigit(name[^1]))
        {
            return null;
        }

        Match match = id_in_name.Match(name);

        return match.Success ? match.Groups["id"].Value : null;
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

    private static string timeAgo(DateTime createdUtc)
    {
        TimeSpan age = DateTime.UtcNow - createdUtc;

        return age.TotalMinutes < 1 ? "just now"
            : age.TotalHours < 1 ? $"{(int)age.TotalMinutes} min ago"
            : age.TotalDays < 1 ? $"{(int)age.TotalHours} h ago"
            : age.TotalDays < 2 ? "1 day ago"
            : age.TotalDays < 30 ? $"{(int)age.TotalDays} days ago"
            : createdUtc.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    }

    #endregion

    #region Skins

    private async Task loadSkins(BrowseFeed feed, int version)
    {
        var body = new Dictionary<string, object>
        {
            ["assetType"] = skin_types[Math.Max(0, skinType.Selected)],
            ["page"] = feed.Page + 1,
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
        feed.TotalPages = Math.Max(1, getInt(root, "totalPages", 1));

        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
        {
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
        string previewUrl = getString(asset, "previewUrl");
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
        ((StyleBoxFlat)row.GetThemeStylebox("panel")).BgColor = new(1, 1, 1, 0.04f);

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

            // Skin packs show their gameplay screenshot, wider than an asset image
            if (type == "rhs")
            {
                image.CustomMinimumSize = new(120, 68);
                image.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
            }

            content.AddChild(image);
            loadImage(image, type == "rhs" ? previewUrl : url);
        }

        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        text.AddChild(label(name, 17));
        text.AddChild(
            label(string.Format(CultureInfo.InvariantCulture, "{0}by {1}  •  {2} downloads", typeLabel(type) + "  •  ", owner, downloads), 13, 0.7f)
        );
        content.AddChild(text);

        string key = $"skin:{id}";
        var install = button(installedSkinAssets.Contains(key) ? "Installed" : "Install", null);
        install.TooltipText = type switch
        {
            "colorset" => "Saves the colorset and selects it",
            "rhs" => "Installs the skin pack as a new skin (its cursor, border, note image and colors) and selects it",
            _ => $"Applies it to the \"{online_skin_name}\" skin (a copy of your current skin) and selects that skin",
        };
        install.Disabled = installedSkinAssets.Contains(key) || string.IsNullOrEmpty(url);
        install.Pressed += () => installSkinAsset(key, type, name, url, colors, install);
        content.AddChild(install);

        return row;
    }

    private static string typeLabel(string type) =>
        type switch
        {
            "rhs" => "SKIN",
            _ => type.ToUpperInvariant(),
        };

    private async void installSkinAsset(string key, string type, string name, string url, List<Color> colors, Button button)
    {
        string packProfile = null;
        bool videoBackground = false;
        button.Disabled = true;
        button.Text = "Installing...";

        try
        {
            var settings = SettingsManager.Instance.Settings;

            if (type == "colorset")
            {
                if (colors.Count == 0)
                {
                    colors = RhsSkin.ParseColors(Encoding.UTF8.GetString(await getBytes(checkedUri(url))));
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
            else if (type == "rhs")
            {
                byte[] data = await getBytes(checkedUri(url));
                string skinName = RhsSkin.Install(data, name, key, out RhsSkin.Contents contents);

                if (usePackSettings.ButtonPressed && contents.Settings.Count > 0)
                {
                    // Your profile is saved as it is; the pack's settings go into a copy named after the pack
                    SettingsManager.Save();
                    packProfile = freeProfileName(skinName);
                    SettingsManager.SetCurrentProfile(packProfile);
                    RhsSkin.ApplySettings(contents, settings);
                }

                // The pack's note image and colors only show while the note settings follow the skin
                if (contents.Note != null)
                {
                    followSkin(settings.NoteMesh);
                }

                if (contents.Colors.Count > 0)
                {
                    followSkin(settings.NoteColors);
                }

                selectSkin(skinName);

                if (packProfile != null)
                {
                    SettingsManager.Save();
                    SettingsMenu.Instance?.UpdateProfileSelection();
                }

                videoBackground = contents.HasVideoBackground && !VideoBackground.Supported;
            }
            else
            {
                string target = type switch
                {
                    "cursor" => "game/cursor.png",
                    "border" => "game/grid.png",
                    "note" => SkinManager.NOTE_IMAGE,
                    _ => throw new InvalidOperationException($"Unsupported asset type {type}"),
                };

                byte[] data = await getBytes(checkedUri(url));
                Image image = util.Misc.LoadImageFromBuffer(data) ?? throw new InvalidOperationException("Not an image");

                string skinDirectory = ensureOnlineSkin();
                string targetPath = $"{skinDirectory}/{target}";

                Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                image.SavePng(targetPath);

                if (type == "note")
                {
                    followSkin(settings.NoteMesh);
                }

                selectSkin(online_skin_name);
            }

            installedSkinAssets.Add(key);

            // The row is freed if the list was refreshed while downloading
            if (IsInstanceValid(button))
            {
                button.Text = "Installed";
            }

            // Installed assets are applied right away; the toast points at the setting that switches them
            string setting = type == "colorset" ? "Colors" : "Skin";
            _ = ToastNotification.Notify(
                string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Installed and applied {0}. Click to change it in settings"), name),
                0,
                true,
                false,
                () => SettingsMenu.Instance?.ShowSetting(setting)
            );

            if (packProfile != null)
            {
                _ = ToastNotification.Notify(
                    string.Format(
                        util.I18n.LocaleCulture,
                        util.I18n.Tr("Its settings are in the new profile {0}. Switch profiles at the top of Settings"),
                        packProfile
                    ),
                    0,
                    true,
                    false
                );
            }

            if (videoBackground)
            {
                _ = ToastNotification.Notify(
                    util.I18n.Tr("This pack's background is a video, which cannot play because the video decoder is missing"),
                    1,
                    true,
                    false
                );
            }
        }
        catch (Exception exception)
        {
            Logger.Log($"Skin asset install failed: {exception.Message}", true);

            if (IsInstanceValid(button))
            {
                button.Disabled = false;
                button.Text = "Retry";
            }

            _ = ToastNotification.Notify(string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Could not install {0}"), name), 2, true, false);
        }
    }

    /// <summary>
    /// <paramref name="name"/>, or name-2, name-3... when a settings profile with that name already exists
    /// </summary>
    private static string freeProfileName(string name)
    {
        string profiles = $"{Constants.USER_FOLDER}/profiles";
        string candidate = name;

        for (int i = 2; File.Exists($"{profiles}/{candidate}.json"); i++)
        {
            candidate = $"{name}-{i}";
        }

        return candidate;
    }

    /// <summary>
    /// Makes a note setting use the skin's own choice. Usually it already does, so this rarely reloads the skin.
    /// </summary>
    private static void followSkin(SettingsItem<string> setting)
    {
        if (setting.Value != "skin")
        {
            setting.Value = "skin";
        }
    }

    /// <summary>
    /// Selects <paramref name="skinName"/>, or reloads it when it is already selected
    /// </summary>
    private static void selectSkin(string skinName)
    {
        var settings = SettingsManager.Instance.Settings;

        if (!settings.Skin.List.Values.Contains(skinName))
        {
            settings.Skin.List.Values.Add(skinName);
            SettingsMenu.Instance?.RefreshList(settings.Skin);
        }

        if (settings.Skin.Value == skinName)
        {
            SkinManager.Load();
        }
        else
        {
            settings.Skin.Value = skinName;
        }

        SettingsMenu.Instance?.RefreshList(settings.NoteMesh);
        SettingsMenu.Instance?.RefreshList(settings.NoteColors);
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

        RhsSkin.CopyDirectory(source, target);

        return target;
    }

    #endregion

    #region Helpers

    private static HttpClient createHttpClient()
    {
        // Redirects are followed manually so every hop is checked against the host allowlist
        // No total timeout: large maps take long on slow connections. Requests time out per request instead (see getBytes)
        var client = new HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RhythiaPlus/1.0");

        return client;
    }

    private static async Task<JsonDocument> post(string endpoint, Dictionary<string, object> body)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(api_timeout_seconds));
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await http.PostAsync(api_url + endpoint, content, timeout.Token);

        response.EnsureSuccessStatusCode();

        await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token);

        return await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
    }

    private static Uri checkedUri(string url) => checkedUri(new Uri(url));

    /// <summary>
    /// Only allows https downloads from rhythia.com, its subdomains and the Community server (exact host match, no lookalike domains)
    /// </summary>
    private static Uri checkedUri(Uri uri)
    {
        string host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
        bool allowed = host == community_host || host == "rhythia.com" || host.EndsWith(".rhythia.com", StringComparison.Ordinal);

        if (uri.Scheme != Uri.UriSchemeHttps || !allowed)
        {
            throw new InvalidOperationException("Unexpected download host");
        }

        return uri;
    }

    private static async Task<byte[]> getBytes(Uri uri)
    {
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            // Times out waiting for the response headers, then whenever the body stalls; a slow but steady download keeps going
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(connect_timeout_seconds));
            using HttpResponseMessage response = await http.GetAsync(checkedUri(uri), HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            int status = (int)response.StatusCode;

            if (status is >= 300 and < 400 && response.Headers.Location != null)
            {
                uri = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(uri, response.Headers.Location);
                continue;
            }

            response.EnsureSuccessStatusCode();

            long? length = response.Content.Headers.ContentLength;

            if (length > max_download_bytes)
            {
                throw new InvalidOperationException("Download is too large");
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var data = new MemoryStream((int)(length ?? 0));
            byte[] chunk = new byte[81920];

            while (true)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(stall_timeout_seconds));

                int read = await stream.ReadAsync(chunk, timeout.Token);

                if (read == 0)
                {
                    break;
                }

                if (data.Length + read > max_download_bytes)
                {
                    throw new InvalidOperationException("Download is too large");
                }

                data.Write(chunk, 0, read);
            }

            return data.ToArray();
        }

        throw new InvalidOperationException("Too many redirects");
    }

    /// <param name="stillWanted">Checked once the image arrives; the image is dropped if this returns false</param>
    private static async void loadImage(TextureRect target, string url, Func<bool> stillWanted = null)
    {
        Texture2D texture = await fetchImage(url);

        if (texture != null && IsInstanceValid(target) && (stillWanted == null || stillWanted()))
        {
            target.Texture = texture;
        }
    }

    /// <summary>
    /// Downloads an image, or returns null when that fails: covers are optional
    /// </summary>
    private static async Task<Texture2D> fetchImage(string url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        try
        {
            Image image = util.Misc.LoadImageFromBuffer(await getBytes(checkedUri(url)));

            return image == null ? null : ImageTexture.CreateFromImage(image);
        }
        catch (Exception)
        {
            return null;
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

    private static HBoxContainer optionRow()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);

        return row;
    }

    private static PanelContainer rowContainer(out HBoxContainer content)
    {
        var row = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeStyleboxOverride("panel", panelStyle(0.35f, 6));

        content = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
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
            MouseFilter = MouseFilterEnum.Ignore,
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

    private static Label wrappedLabel(string text, int size, float alpha = 1)
    {
        Label label = BrowseMenu.label(text, size, alpha);
        label.ClipText = false;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;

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
