using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using util;

/// <summary>
/// The saved replays, to watch, share or delete
/// </summary>
public partial class ReplayPopup : PopupPanel
{
    private const int page = 60;

    private static ReplayPopup instance;

    private List<ReplayLibrary.Entry> entries = [];
    private string mapName;
    private int shown = page;
    private int loads;

    private Button allMaps;
    private Button thisMap;
    private VBoxContainer rows;
    private ScrollContainer scroll;
    private Label empty;
    private FileDialog importDialog;

    /// <summary>
    /// Opens the list, only with the replays of <paramref name="map"/> if one is given
    /// </summary>
    public static ReplayPopup Open(Map map = null)
    {
        if (!IsInstanceValid(instance))
        {
            instance = new ReplayPopup { Name = "ReplayPopup" };
            SceneManager.Root.AddChild(instance);
        }

        instance.setMap(map?.Name);
        instance.PopupCentered(new(820, 540));
        _ = instance.load();

        return instance;
    }

    public override void _Ready()
    {
        VBoxContainer list = PopupStyle.Setup(this);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        list.AddChild(header);

        header.AddChild(new Label { Text = "Replays", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

        var group = new ButtonGroup();
        allMaps = filter("AllMaps", "All Maps", group, () => setMap(null));
        thisMap = filter("ThisMap", "This Map", group, () => setMap(MapInfo.Instance?.Map?.Name));
        header.AddChild(allMaps);
        header.AddChild(thisMap);
        header.AddChild(new Control { CustomMinimumSize = new(12, 0) });
        header.AddChild(PopupStyle.Button("Import...", () => importDialog.PopupCentered(new(800, 560)), "Add .phxr files you got from others"));
        header.AddChild(
            PopupStyle.Button("Open Folder", () => OS.ShellOpen(Path.GetFullPath(ReplayLibrary.Folder)), "Opens the folder with your replay files")
        );
        header.AddChild(PopupStyle.Button("Close", Hide));

        empty = new Label
        {
            Name = "Empty",
            Modulate = new(1, 1, 1, 0.6f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        list.AddChild(empty);

        scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        list.AddChild(scroll);

        rows = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(rows);

        importDialog = new FileDialog
        {
            Title = "Import Replays",
            FileMode = FileDialog.FileModeEnum.OpenFiles,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = [$"*.{ReplayLibrary.EXTENSION} ; Replays"],
            UseNativeDialog = true,
        };
        importDialog.FilesSelected += files => ReplayLibrary.Import(files);
        AddChild(importDialog);

        ReplayLibrary.Changed += onChanged;
    }

    public override void _ExitTree()
    {
        ReplayLibrary.Changed -= onChanged;
    }

    private void onChanged()
    {
        if (Visible)
        {
            _ = load();
        }
    }

    private static Button filter(string name, string text, ButtonGroup group, Action pressed)
    {
        Button button = PopupStyle.Button(text, pressed);
        button.Name = name;
        button.ToggleMode = true;
        button.ButtonGroup = group;

        return button;
    }

    private void setMap(string name)
    {
        mapName = name;
        shown = page;
        thisMap.Disabled = MapInfo.Instance?.Map == null;
        allMaps.SetPressedNoSignal(name == null);
        thisMap.SetPressedNoSignal(name != null);
        scroll.ScrollVertical = 0;
        showRows();
    }

    /// <summary>
    /// Reads the files again, in the background as there can be thousands
    /// </summary>
    private async Task load()
    {
        int current = ++loads;
        List<ReplayLibrary.Entry> read = [];

        try
        {
            read = await Task.Run(ReplayLibrary.List);
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }

        // A newer one started in the meantime
        if (IsInstanceValid(this) && current == loads)
        {
            entries = read;
            showRows();
        }
    }

    private void showRows()
    {
        foreach (Node row in rows.GetChildren())
        {
            rows.RemoveChild(row);
            row.QueueFree();
        }

        List<ReplayLibrary.Entry> matching = [.. entries.Where(entry => mapName == null || entry.MapID == mapName)];

        empty.Text = mapName == null ? "No replays yet" : "No replays of this map yet";
        empty.Visible = matching.Count == 0;
        scroll.Visible = matching.Count > 0;

        foreach (ReplayLibrary.Entry entry in matching.Take(shown))
        {
            rows.AddChild(createRow(entry));
        }

        if (matching.Count > shown)
        {
            rows.AddChild(
                PopupStyle.Button(
                    "Show More",
                    () =>
                    {
                        shown += page;
                        showRows();
                    }
                )
            );
        }
    }

    private PanelContainer createRow(ReplayLibrary.Entry entry)
    {
        bool installed = entry.Map != null;

        var row = new PanelContainer();
        StyleBoxFlat style = PopupStyle.Box(new(1, 1, 1, 0.03f), new(1, 1, 1, 0.06f), 6, 10);
        style.ContentMarginTop = style.ContentMarginBottom = 6;
        row.AddThemeStyleboxOverride("panel", style);

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 6);
        row.AddChild(columns);

        var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        texts.AddThemeConstantOverride("separation", 0);
        columns.AddChild(texts);

        texts.AddChild(label("Title", entry.Title, 15, 1));
        texts.AddChild(label("Details", details(entry), 12, 0.6f));

        Button watch = PopupStyle.Button("Watch", () => this.watch(entry), installed ? null : "This map is not installed");
        watch.Name = "Watch";
        watch.Disabled = !installed;
        columns.AddChild(watch);
        columns.AddChild(PopupStyle.Button("Export", () => export(entry), "Saves a copy to send to others"));
        columns.AddChild(PopupStyle.Button("Delete", () => ReplayLibrary.Delete(entry), "Moves the replay to the trash"));

        foreach (Button button in columns.GetChildren().OfType<Button>())
        {
            button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        }

        return row;
    }

    private static Label label(string name, string text, int size, float opacity)
    {
        var label = new Label
        {
            Name = name,
            Text = text,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            Modulate = new(1, 1, 1, opacity),
        };
        label.AddThemeFontSizeOverride("font_size", size);

        return label;
    }

    private static string details(ReplayLibrary.Entry entry)
    {
        CultureInfo culture = CultureInfo.InvariantCulture;
        List<string> parts = [];

        if (entry.Imported)
        {
            parts.Add(I18n.Tr("Imported"));
        }

        parts.Add(entry.Time.ToString("yyyy-MM-dd HH:mm", culture));
        parts.Add(
            entry.Passed ? I18n.Tr("Passed")
            : entry.Failed ? I18n.Tr("Failed at {0}", util.String.FormatTime(Math.Max(0, entry.End) / 1000))
            : I18n.Tr("Disqualified")
        );
        parts.Add($"{entry.Accuracy.ToString("0.00", culture)}%");
        parts.Add(I18n.TrN("{0} miss", "{0} misses", entry.Misses, entry.Misses));

        if (entry.Speed != 1)
        {
            parts.Add($"{entry.Speed.ToString("0.00", culture)}x");
        }

        if (entry.StartFrom > 0)
        {
            parts.Add(I18n.Tr("from {0}", util.String.FormatTime(entry.StartFrom / 1000)));
        }

        if (entry.Modifiers.Length > 0)
        {
            parts.Add(string.Join(", ", entry.Modifiers));
        }

        return string.Join(" · ", parts);
    }

    private void watch(ReplayLibrary.Entry entry)
    {
        if (ReplayLibrary.Watch(entry.Path))
        {
            Hide();
        }
    }

    private static void export(ReplayLibrary.Entry entry)
    {
        try
        {
            OS.ShellShowInFileManager(Path.GetFullPath(ReplayLibrary.Export(entry)));
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
            _ = ToastNotification.Notify("Could not export the replay", 2);
        }
    }
}
