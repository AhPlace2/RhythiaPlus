using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

/// <summary>
/// Popup for creating and editing note colorsets (user/colorsets/*.txt)
/// </summary>
public partial class ColorsetEditor : PopupPanel
{
    private static ColorsetEditor instance;

    private LineEdit nameEdit;
    private HFlowContainer colorList;

    public static void Open()
    {
        if (!IsInstanceValid(instance))
        {
            instance = new ColorsetEditor();
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(instance);
        }

        instance.load();
        instance.PopupCentered(new(560, 360));
    }

    public override void _Ready()
    {
        Transient = true;
        Exclusive = false;

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        AddChild(margin);

        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 8);
        margin.AddChild(list);

        list.AddChild(new Label { Text = "Colorset Editor" });

        nameEdit = new LineEdit { PlaceholderText = "Colorset name" };
        list.AddChild(nameEdit);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        list.AddChild(scroll);

        colorList = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        colorList.AddThemeConstantOverride("h_separation", 6);
        colorList.AddThemeConstantOverride("v_separation", 6);
        scroll.AddChild(colorList);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 6);
        list.AddChild(buttons);

        buttons.AddChild(button("Add Color", () => addColor(Colors.White)));
        buttons.AddChild(button("Save & Use", save));
        buttons.AddChild(button("Close", Hide));
    }

    private void load()
    {
        var settings = SettingsManager.Instance.Settings;
        SkinProfile skin = SkinManager.Instance.Skin;

        nameEdit.Text = settings.NoteColors.Value == "skin" ? $"{skin.Config.NoteColors} (custom)" : settings.NoteColors.Value;

        foreach (Node child in colorList.GetChildren())
        {
            child.QueueFree();
        }

        foreach (Color color in skin.NoteColors)
        {
            addColor(color);
        }
    }

    private void addColor(Color color)
    {
        var entry = new HBoxContainer();
        entry.AddThemeConstantOverride("separation", 2);

        var picker = new ColorPickerButton
        {
            Color = color,
            EditAlpha = false,
            CustomMinimumSize = new(56, 32),
        };
        entry.AddChild(picker);

        var remove = button("x", () => entry.QueueFree());
        remove.TooltipText = "Remove color";
        entry.AddChild(remove);

        colorList.AddChild(entry);
    }

    private void save()
    {
        string name = util.String.SanitizeControlCharacters(nameEdit.Text ?? "").Trim();

        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid.ToString(), "");
        }

        if (name == "" || name == "skin")
        {
            _ = ToastNotification.Notify("Enter a colorset name", 1);
            return;
        }

        List<Color> colors =
        [
            .. colorList.GetChildren().Where(child => !child.IsQueuedForDeletion()).Select(child => child.GetChild<ColorPickerButton>(0).Color),
        ];

        if (colors.Count == 0)
        {
            _ = ToastNotification.Notify("Add at least one color", 1);
            return;
        }

        string directory = $"{Constants.USER_FOLDER}/colorsets";
        Directory.CreateDirectory(directory);
        File.WriteAllText($"{directory}/{name}.txt", string.Join(",", colors.Select(color => color.ToHtml(false))));

        var settings = SettingsManager.Instance.Settings;

        if (!settings.NoteColors.List.Values.Contains(name))
        {
            settings.NoteColors.List.Values.Add(name);
            SettingsMenu.Instance?.RefreshList(settings.NoteColors);
        }

        if (settings.NoteColors.Value == name)
        {
            SkinManager.Load();
        }
        else
        {
            settings.NoteColors.Value = name;
        }

        _ = ToastNotification.Notify(string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Saved colorset {0}"), name), 0, true, false);
        Hide();
    }

    private static Button button(string text, System.Action pressed)
    {
        var button = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        button.Pressed += pressed;

        return button;
    }
}
