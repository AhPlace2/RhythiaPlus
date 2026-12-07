using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Godot;
using util;

/// <summary>
/// Changes a map's difficulty, BPM, tags and cover
/// </summary>
public partial class MapEditPopup : PopupPanel
{
    private static MapEditPopup instance;

    private Map map;
    private string coverPath;

    private Label title;
    private OptionButton difficulty;
    private LineEdit difficultyName;
    private LineEdit bpm;
    private LineEdit tags;
    private TextureRect cover;
    private Label status;
    private FileDialog coverDialog;
    private int shownDifficulty;

    public static MapEditPopup Open(Map map)
    {
        if (!IsInstanceValid(instance))
        {
            instance = new MapEditPopup { Name = "MapEditPopup" };
            SceneManager.Root.AddChild(instance);
        }

        instance.show(map);
        instance.PopupCentered(new(580, 0));

        return instance;
    }

    public override void _Ready()
    {
        VBoxContainer list = PopupStyle.Setup(this);

        title = new Label { AutoTranslateMode = AutoTranslateModeEnum.Disabled, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        list.AddChild(title);

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 14);
        list.AddChild(columns);

        var coverColumn = new VBoxContainer();
        columns.AddChild(coverColumn);

        cover = new TextureRect
        {
            CustomMinimumSize = new(150, 150),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
        };
        coverColumn.AddChild(cover);
        coverColumn.AddChild(PopupStyle.Button("Change Cover...", () => coverDialog.PopupCentered(new(800, 560))));

        var fields = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        fields.AddThemeConstantOverride("h_separation", 10);
        fields.AddThemeConstantOverride("v_separation", 8);
        columns.AddChild(fields);

        difficulty = new OptionButton { Name = "Difficulty", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

        foreach (string name in Constants.DIFFICULTIES)
        {
            difficulty.AddItem(name);
        }

        difficulty.ItemSelected += index =>
        {
            // A name of the mapper's own stays
            if (difficultyName.Text == Constants.DIFFICULTIES[shownDifficulty])
            {
                difficultyName.Text = Constants.DIFFICULTIES[index];
            }

            shownDifficulty = (int)index;
        };

        difficultyName = lineEdit("DifficultyName");
        bpm = lineEdit("Bpm");
        tags = lineEdit("Tags");
        tags.PlaceholderText = "jumps, stream, ...";
        tags.TooltipText = "Separate them with commas. The search in the Play menu finds them";

        addField(fields, "Difficulty", difficulty);
        addField(fields, "Shown as", difficultyName);
        addField(fields, "BPM", bpm);
        addField(fields, "Tags", tags);

        status = new Label
        {
            Name = "Status",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(1, 0.6f, 0.6f),
            Visible = false,
        };
        list.AddChild(status);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 6);
        list.AddChild(buttons);
        buttons.AddChild(PopupStyle.Button("Cancel", Hide));
        buttons.AddChild(PopupStyle.Button("Save", Save));

        coverDialog = new FileDialog
        {
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenFile,
            UseNativeDialog = true,
            Title = "Choose a cover",
            Filters = ["*.png,*.jpg,*.jpeg,*.webp,*.bmp;Images"],
        };
        coverDialog.FileSelected += ChooseCover;
        AddChild(coverDialog);
    }

    public void ChooseCover(string path)
    {
        try
        {
            using Image image = Misc.LoadImageFromBuffer(File.ReadAllBytes(path)) ?? throw new InvalidDataException("The image can't be read");
            cover.Texture = ImageTexture.CreateFromImage(image);
            coverPath = path;
            showError("");
        }
        catch (Exception exception)
        {
            showError(exception.Message);
        }
    }

    public void Save()
    {
        string entered = bpm.Text.Trim().Replace(',', '.');
        double value = 0;

        if (entered != "" && !double.TryParse(entered, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
        {
            value = -1;
        }

        if (value is not (0 or (>= MapTiming.MIN_BPM and <= MapTiming.MAX_BPM)))
        {
            showError(I18n.Tr("The BPM has to be a number from {0} to {1}", MapTiming.MIN_BPM, MapTiming.MAX_BPM));
            return;
        }

        try
        {
            MapEditor.Save(map, new(difficulty.Selected, difficultyName.Text, value, tags.Text, coverPath));
            Hide();
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
            showError(exception.Message);
        }
    }

    private void show(Map map)
    {
        this.map = map;
        coverPath = null;
        shownDifficulty = Math.Clamp(map.Difficulty, 0, Constants.DIFFICULTIES.Length - 1);

        title.Text = map.PrettyTitle;
        difficulty.Select(shownDifficulty);
        difficultyName.Text = map.DifficultyName;
        bpm.Text = map.Bpm > 0 ? map.Bpm.ToString("0.###", CultureInfo.InvariantCulture) : "";
        bpm.PlaceholderText = "";
        tags.Text = map.Tags;
        cover.Texture = map.LoadedCover;
        CoverLoader.Load(map, () => IsInstanceValid(this) && this.map == map && coverPath == null, texture => cover.Texture = texture);
        showError("");
        _ = showEstimate(map);
    }

    private async Task showEstimate(Map map)
    {
        double estimate = await MapTiming.EstimateInBackground(map);

        if (IsInstanceValid(this) && this.map == map && estimate > 0)
        {
            bpm.PlaceholderText = $"~{estimate.ToString("0.##", CultureInfo.InvariantCulture)}";
        }
    }

    private void showError(string error)
    {
        status.Text = error;
        status.Visible = error != "";
    }

    private static LineEdit lineEdit(string name) => new() { Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

    private static void addField(GridContainer fields, string text, Control control)
    {
        fields.AddChild(new Label { Text = text });
        fields.AddChild(control);
    }
}
