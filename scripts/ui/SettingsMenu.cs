using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using Godot;

public partial class SettingsMenu : ColorRect
{
    public static SettingsMenu Instance;

    public bool Shown = false;
    public bool WasSkinPreviewToggled = false;

    private Dictionary<string, Panel> settingPanels = [];
    private Button hideButton;
    private Button showSkinPreview;
    private Button refreshPreview;
    private Panel holder;
    private Panel header;
    private Panel skinPreviewPanel;
    private OptionButton profilesButton;
    private VBoxContainer sidebar;
    private Panel categories;

    private ColorRect sidebarCategoryTemplate;
    private ScrollContainer categoryTemplate;

    private ScrollContainer selectedCategory;

    private LineEdit searchBox;
    private readonly Dictionary<ScrollContainer, Button> sidebarButtons = [];
    private readonly List<(ISettingsItem Setting, Panel Panel, ScrollContainer Category)> searchEntries = [];

    [Export]
    public FileDialog ImportNightlyDialog;

    [Export]
    public FileDialog UserFolderDialog;

    public override void _Ready()
    {
        Instance = this;

        hideButton = GetNode<Button>("Hide");
        holder = GetNode<Panel>("Holder");
        skinPreviewPanel = GetNode<Panel>("SkinPreviewPanel");
        skinPreviewPanel.GetNode("SkinPreview/SubViewport").AddChild(new LivePreview());
        header = holder.GetNode<Panel>("Header");
        showSkinPreview = header.GetNode<Button>("ShowSkinPreview");
        refreshPreview = header.GetNode<Button>("RefreshSkinPreview");
        profilesButton = header.GetNode<OptionButton>("Profiles");
        sidebar = holder.GetNode("Sidebar").GetNode<VBoxContainer>("Container");
        categories = holder.GetNode<Panel>("Categories");

        sidebarCategoryTemplate = sidebar.GetNode<ColorRect>("SidebarCategoryTemplate");
        categoryTemplate = categories.GetNode<ScrollContainer>("CategoryTemplate");

        Modulate = Color.Color8(255, 255, 255, 0);

        LineEdit profileEdit = header.GetNode<LineEdit>("ProfileEdit");

        header.GetNode<Button>("CreateProfile").Pressed += () =>
        {
            profileEdit.Visible = !profileEdit.Visible;
        };

        profileEdit.TextSubmitted += (profile) =>
        {
            profile = profile.Trim();

            // The name becomes a file name, and a profile that cannot be saved would fail every later save
            if (!isValidProfileName(profile))
            {
                ToastNotification.Notify("Invalid profile name", 2);
                return;
            }

            if (File.Exists($"{Constants.USER_FOLDER}/profiles/{profile}.json"))
            {
                ToastNotification.Notify("A profile with this name already exists", 2);
                return;
            }

            profileEdit.Visible = false;

            SettingsManager.Save();
            SettingsManager.SetCurrentProfile(profile);
            SettingsManager.Reload();

            UpdateProfileSelection();
        };

        profilesButton.ItemSelected += (index) =>
        {
            string profile = profilesButton.GetItemText((int)index);

            if (profile == SettingsManager.GetCurrentProfile())
            {
                return;
            }

            SettingsManager.Save();
            SettingsManager.SetCurrentProfile(profile);
            SettingsManager.Load();
        };

        UpdateProfileSelection();

        Panel settingTemplate = categoryTemplate.GetNode("Container").GetNode<Panel>("SettingTemplate");
        CheckButton checkButtonTemplate = settingTemplate.GetNode<CheckButton>("CheckButton");
        HSlider sliderTemplate = settingTemplate.GetNode<HSlider>("Slider");
        LineEdit sliderLineEditTemplate = settingTemplate.GetNode<LineEdit>("SliderLineEdit");
        LineEdit lineEditTemplate = settingTemplate.GetNode<LineEdit>("LineEdit");
        HBoxContainer buttonHboxTemplate = settingTemplate.GetNode<HBoxContainer>("ButtonHBoxContainer");
        HBoxContainer optionButtonHboxTemplate = settingTemplate.GetNode<HBoxContainer>("OptionButtonHBoxContainer");
        OptionButton optionButtonTemplate = optionButtonHboxTemplate.GetNode<OptionButton>("OptionButton");
        Button buttonTemplate = buttonHboxTemplate.GetNode<Button>("Button");
        Button colorButtonTemplate = settingTemplate.GetNode<Button>("ColorButton");
        Button pickerHiderTemplate = settingTemplate.GetNode<Button>("PickerHide");
        ColorPicker colorPickerTemplate = settingTemplate.GetNode<ColorPicker>("ColorPicker");

        settingTemplate.Visible = false;

        List<Node> controlTemplates = [];

        foreach (Node child in settingTemplate.GetChildren())
        {
            if (child.Name == "Title")
            {
                continue;
            }

            settingTemplate.RemoveChild(child);
            controlTemplates.Add(child);
        }

        double start = Time.GetTicksUsec();

        foreach (KeyValuePair<SettingsSection, List<ISettingsItem>> section in SettingsManager.Instance.Settings.ToOrderedSectionList())
        {
            if (section.Key == SettingsSection.None)
            {
                continue;
            }

            string sectionName = section.Key.ToString();

            ScrollContainer category = categoryTemplate.Duplicate() as ScrollContainer;
            category.Name = sectionName;

            categories.AddChild(category);

            ColorRect sidebarCategory = sidebarCategoryTemplate.Duplicate() as ColorRect;
            Button sidebarButton = sidebarCategory.GetNode<Button>("Button");

            sidebarCategory.Name = sectionName;
            sidebarCategory.Visible = true;
            sidebarButton.Text = sectionName.ToUpper();
            sidebarButton.Pressed += () =>
            {
                SelectCategory(category);
            };

            sidebar.AddChild(sidebarCategory);
            sidebarButtons[category] = sidebarButton;

            if (selectedCategory == null)
            {
                SelectCategory(category);
            }

            VBoxContainer container = category.GetNode<VBoxContainer>("Container");

            foreach (ISettingsItem setting in section.Value)
            {
                if (!setting.Visible)
                {
                    continue;
                }

                Panel panel = settingTemplate.Duplicate() as Panel;
                panel.Name = setting.Id;
                panel.Visible = true;

                Label title = panel.GetNode<Label>("Title");
                title.Text = setting.Title;
                title.TooltipText = setting.Description;
                setupResetOnRightClick(setting, title);

                if (setting.Type == typeof(bool))
                {
                    CheckButton checkButton = checkButtonTemplate.Duplicate() as CheckButton;

                    setupToggle(setting, checkButton);
                    panel.AddChild(checkButton);
                }
                else if (setting.Slider != null)
                {
                    HSlider slider = sliderTemplate.Duplicate() as HSlider;
                    LineEdit lineEdit = sliderLineEditTemplate.Duplicate() as LineEdit;

                    setupSlider(setting, slider, lineEdit);
                    panel.AddChild(slider);
                    panel.AddChild(lineEdit);
                }
                else if (setting.Type == typeof(string) && setting.List == null)
                {
                    LineEdit lineEdit = lineEditTemplate.Duplicate() as LineEdit;

                    setupInput(setting, lineEdit);
                    panel.AddChild(lineEdit);
                }
                else if (setting.Type == typeof(Color))
                {
                    Button colorButton = colorButtonTemplate.Duplicate() as Button;
                    ColorPicker picker = colorPickerTemplate.Duplicate() as ColorPicker;
                    Button pickerHider = pickerHiderTemplate.Duplicate() as Button;

                    setupColorPicker(setting, colorButton, picker, pickerHider);
                    panel.AddChild(colorButton);
                    panel.AddChild(pickerHider);
                    panel.AddChild(picker);
                }
                else if (setting.List != null)
                {
                    HBoxContainer hbox = optionButtonHboxTemplate.Duplicate() as HBoxContainer;
                    panel.AddChild(hbox);

                    OptionButton optionButton = optionButtonTemplate.Duplicate() as OptionButton;
                    setupList(setting, optionButton);
                    hbox.AddChild(optionButton);
                }
                if (setting.Type == typeof(Variant))
                {
                    var item = setting as SettingsItem<Variant>;
                    if (item?.Buttons != null)
                    {
                        HBoxContainer hbox = buttonHboxTemplate.Duplicate() as HBoxContainer;
                        panel.AddChild(hbox);

                        foreach (var settingButton in item.Buttons)
                        {
                            Button button = buttonTemplate.Duplicate() as Button;
                            setupButton(settingButton, button);
                            hbox.AddChild(button);
                        }
                    }
                }

                container.AddChild(panel);
                settingPanels[setting.Id] = panel;
                searchEntries.Add((setting, panel, category));
            }

            settingTemplate.QueueFree();
        }

        // Detached templates are not freed with the menu
        util.Misc.FreeDetached(controlTemplates);

        setupSearch();

        Rhythia.Instance.FilesDropped += onFilesDropped;
        // Scenes are cached: the menu leaves the tree for every song and comes back, but _Ready runs only once
        TreeEntered += () => Rhythia.Instance.FilesDropped += onFilesDropped;

        Logger.Log($"SETTINGS MENU: {(Time.GetTicksUsec() - start) / 1000}ms");

        HideMenu();

        hideButton.Pressed += HideMenu;
        ImportNightlyDialog.FileSelected += SettingsProfile.ImportFromNightlySettings;
        showSkinPreview.Pressed += ToggleSkinPreview;
        refreshPreview.Pressed += RefreshPreview;
        UserFolderDialog.DirSelected += SettingsProfile.ConfigureSetUserFolderPath;
    }

    // Adding GetViewport().SetInputAsHandled() will prevent the Quit popup from appearing when clicking ESC in settings
    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey eventKey && eventKey.Pressed)
        {
            switch (eventKey.Keycode)
            {
                case Key.O:
                    if (eventKey.IsCommandOrControlPressed())
                    {
                        ShowMenu(!Shown);
                        GetViewport().SetInputAsHandled();
                    }
                    break;
                case Key.F:
                    if (Shown && eventKey.IsCommandOrControlPressed())
                    {
                        searchBox.GrabFocus();
                        searchBox.SelectAll();
                        GetViewport().SetInputAsHandled();
                    }
                    break;
                case Key.Escape:
                    if (Shown && searchBox.HasFocus() && searchBox.Text != "")
                    {
                        searchBox.Text = "";
                        applySearch("");
                        GetViewport().SetInputAsHandled();
                    }
                    else if (Shown)
                    {
                        ShowMenu(false);
                        GetViewport().SetInputAsHandled();
                    }
                    break;
            }
        }
    }

    public override void _Draw()
    {
        if (WasSkinPreviewToggled)
        {
            int offsetPreview = (int)GetViewportRect().Size.X / 14;
            int offsetHolder = (int)GetViewportRect().Size.X / -7;

            holder.OffsetLeft = offsetHolder;
            holder.OffsetRight = offsetHolder;

            skinPreviewPanel.OffsetLeft = offsetPreview;
            skinPreviewPanel.OffsetRight = offsetPreview;
        }
        else
        {
            holder.OffsetLeft = 0;
            holder.OffsetRight = 0;
        }
    }

    public void ShowMenu(bool show = true)
    {
        Shown = show;
        hideButton.MouseFilter = show ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;

        CallDeferred("move_to_front");

        if (Shown)
        {
            Visible = true;
            holder.OffsetTop = 25;
            holder.OffsetBottom = 25;
        }

        Tween tween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out).SetParallel();
        tween.TweenProperty(this, "modulate", Color.Color8(255, 255, 255, (byte)(Shown ? 255 : 0b0)), 0.25);
        tween.TweenProperty(holder, "offset_top", Shown ? 0 : 25, 0.25);
        tween.TweenProperty(holder, "offset_bottom", Shown ? 0 : 25, 0.25);
        tween
            .Chain()
            .TweenCallback(
                Callable.From(() =>
                {
                    Visible = Shown;
                })
            );
    }

    /// <summary>
    /// Adds a search box above the categories that filters settings by title and description across every category
    /// </summary>
    private void setupSearch()
    {
        searchBox = new LineEdit
        {
            Name = "Search",
            PlaceholderText = "Search settings (Ctrl+F)",
            ClearButtonEnabled = true,
            CustomMinimumSize = new(0, 40),
            CaretBlink = true,
            ContextMenuEnabled = false,
        };
        searchBox.AddThemeFontSizeOverride("font_size", 15);
        searchBox.TextChanged += applySearch;
        searchBox.TextSubmitted += _ => searchBox.ReleaseFocus();

        // A margin keeps the focus border inside the scroll area instead of clipped at its edge
        MarginContainer searchMargin = new() { Name = "SearchMargin" };
        searchMargin.AddThemeConstantOverride("margin_left", 12);
        searchMargin.AddThemeConstantOverride("margin_right", 10);
        searchMargin.AddThemeConstantOverride("margin_top", 6);
        searchMargin.AddThemeConstantOverride("margin_bottom", 6);
        searchMargin.AddChild(searchBox);

        sidebar.AddChild(searchMargin);
        sidebar.MoveChild(searchMargin, 0);
    }

    public override void _ExitTree()
    {
        Rhythia.Instance?.FilesDropped -= onFilesDropped;
    }

    /// <summary>
    /// A sound file dropped on the hit or miss sound setting becomes that sound
    /// </summary>
    private void onFilesDropped(string[] files)
    {
        string sound = files.FirstOrDefault(CustomSounds.IsSoundFile);

        if (sound == null)
        {
            return;
        }

        string target = null;

        if (Shown)
        {
            Vector2 mouse = GetViewport().GetMousePosition();

            foreach ((string id, string name) in new[] { ("HitSoundFile", CustomSounds.HIT), ("MissSoundFile", CustomSounds.MISS) })
            {
                if (settingPanels.TryGetValue(id, out Panel panel) && panel.IsVisibleInTree() && panel.GetGlobalRect().HasPoint(mouse))
                {
                    target = name;
                }
            }
        }

        if (target != null)
        {
            CustomSounds.Set(target, sound);
            return;
        }

        _ = ToastNotification.Notify(
            "To use this sound, drop it on Hit Sound File or Miss Sound File in Settings. Click to go there",
            1,
            true,
            true,
            () => ShowSetting("Sound File")
        );
    }

    /// <summary>
    /// Opens the settings with the search box filled in, so a setting can be pointed at from anywhere
    /// </summary>
    public void ShowSetting(string query)
    {
        if (!Shown)
        {
            ShowMenu(true);
        }

        searchBox.Text = query;
        applySearch(query);
    }

    private void applySearch(string query)
    {
        query = query.Trim();
        bool searching = query != "";
        Dictionary<ScrollContainer, int> matches = [];

        foreach ((ISettingsItem setting, Panel panel, ScrollContainer category) in searchEntries)
        {
            bool match =
                !searching
                || contains(setting.Title, query)
                || contains(Tr(setting.Title), query)
                || contains(setting.Description, query)
                || contains(category.Name, query);

            panel.Visible = match;
            matches[category] = matches.GetValueOrDefault(category) + (match ? 1 : 0);
        }

        foreach ((ScrollContainer category, Button button) in sidebarButtons)
        {
            int count = matches.GetValueOrDefault(category);
            string name = category.Name.ToString().ToUpperInvariant();

            button.AutoTranslateMode = searching ? AutoTranslateModeEnum.Disabled : AutoTranslateModeEnum.Inherit;
            button.Text = searching ? $"{Tr(name)} ({count})" : name;
            button.Modulate = new(1, 1, 1, searching && count == 0 ? 0.35f : 1);
        }

        if (searching && matches.GetValueOrDefault(selectedCategory) == 0)
        {
            ScrollContainer first = sidebarButtons.Keys.FirstOrDefault(category => matches.GetValueOrDefault(category) > 0);

            if (first != null)
            {
                SelectCategory(first);
            }
        }
    }

    private static bool contains(string text, string query) =>
        !string.IsNullOrEmpty(text) && text.Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Right-clicking a setting title restores that setting to its default value
    /// </summary>
    private static void setupResetOnRightClick(ISettingsItem setting, Label title)
    {
        if (setting.Type == typeof(Variant) || !setting.Editable)
        {
            return;
        }

        string hint = title.Tr("Right-click to reset to default");
        title.TooltipText = string.IsNullOrEmpty(setting.Description) ? hint : $"{title.Tr(setting.Description)}\n\n{hint}";
        title.TooltipAutoTranslateMode = AutoTranslateModeEnum.Disabled;
        title.MouseFilter = MouseFilterEnum.Stop;
        title.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
            {
                setting.Reset();
                title.AcceptEvent();

                Tween flash = title.CreateTween();
                title.Modulate = new(1, 0.4f, 0.5f);
                flash.TweenProperty(title, "modulate", Colors.White, 0.4);
            }
        };
    }

    public void HideMenu()
    {
        ShowMenu(false);
        Rhythia.SaveProgress();
    }

    public void SelectCategory(ScrollContainer category)
    {
        if (selectedCategory != null)
        {
            sidebar.GetNode<ColorRect>(new(selectedCategory.Name)).Color = Color.Color8(255, 255, 255, 0);
            selectedCategory.Visible = false;
        }

        selectedCategory = category;

        selectedCategory.Visible = true;
        sidebar.GetNode<ColorRect>(new(selectedCategory.Name)).Color = Color.Color8(255, 255, 255, 8);
    }

    public void UpdateProfileSelection()
    {
        // skip default
        while (profilesButton.ItemCount > 1)
        {
            profilesButton.RemoveItem(1);
        }

        string current = SettingsManager.GetCurrentProfile();
        string[] profiles = Directory.GetFiles($"{Constants.USER_FOLDER}/profiles", "*.json");

        // add custom profiles to item list
        for (int i = 0; i < profiles.Length; i++)
        {
            string name = profiles[i].GetFile().GetBaseName();

            if (name != "default")
            {
                profilesButton.AddItem(name);
            }
        }

        // item indices don't always match file order
        for (int i = 0; i < profilesButton.ItemCount; i++)
        {
            string name = profilesButton.GetItemText(i);

            if (name == current)
            {
                profilesButton.Select(i);
            }
        }
    }

    public void ToggleSkinPreview()
    {
        int offsetPreview = (int)GetViewportRect().Size.X / 14;
        int offsetHolder = (int)GetViewportRect().Size.X / -7;

        if (!WasSkinPreviewToggled)
        {
            skinPreviewPanel.Visible = true;

            Tween tween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out).SetParallel();
            tween.TweenProperty(skinPreviewPanel, "modulate", Color.Color8(255, 255, 255, 255), 0.25);
            tween.TweenProperty(skinPreviewPanel, "offset_left", offsetPreview, 0.25);
            tween.TweenProperty(skinPreviewPanel, "offset_right", offsetPreview, 0.25);
            tween.TweenProperty(holder, "offset_left", offsetHolder, 0.25);
            tween.TweenProperty(holder, "offset_right", offsetHolder, 0.25);

            WasSkinPreviewToggled = true;
        }
        else
        {
            Tween tween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out).SetParallel();
            tween.TweenProperty(skinPreviewPanel, "modulate", Color.Color8(0, 0, 0, 0), 0.25);
            tween.TweenProperty(holder, "offset_left", 0, 0.25);
            tween.TweenProperty(holder, "offset_right", 0, 0.25);

            skinPreviewPanel.OffsetLeft = 0;
            skinPreviewPanel.OffsetRight = 0;

            WasSkinPreviewToggled = false;
            skinPreviewPanel.Visible = false;
        }
    }

    public void RefreshPreview()
    {
        SkinManager.Load();
    }

    private static readonly string[] reserved_file_names =
    [
        "CON",
        "PRN",
        "AUX",
        "NUL",
        "COM1",
        "COM2",
        "COM3",
        "COM4",
        "COM5",
        "COM6",
        "COM7",
        "COM8",
        "COM9",
        "LPT1",
        "LPT2",
        "LPT3",
        "LPT4",
        "LPT5",
        "LPT6",
        "LPT7",
        "LPT8",
        "LPT9",
    ];

    /// <summary>
    /// Whether <paramref name="name"/> can be the file name of a profile on every platform
    /// </summary>
    private static bool isValidProfileName(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) == -1
        && name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) == -1
        && !name.Contains("..", StringComparison.Ordinal)
        && !name.EndsWith('.')
        && !name.EndsWith(' ')
        && !reserved_file_names.Contains(name.Split('.')[0].ToUpperInvariant());

    private static void setupToggle(ISettingsItem setting, CheckButton button)
    {
        button.Toggled += value =>
        {
            if ((bool)setting.GetVariant() != value)
            {
                setting.SetVariant(value);
            }
        };

        setting.Updated += value => updateToggle(button, (bool)value);

        updateToggle(button, (bool)setting.GetVariant());
    }

    private static void updateToggle(CheckButton button, bool value)
    {
        button.ButtonPressed = value;
    }

    private void setupSlider(ISettingsItem setting, HSlider slider, LineEdit lineEdit)
    {
        void applyLineEdit()
        {
            // Either '.' or ',' is the decimal separator; there are no thousands separators, so "0,5" is a half
            string text = lineEdit.Text.Trim().Replace(',', '.');

            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            {
                value = double.Parse(lineEdit.PlaceholderText, CultureInfo.InvariantCulture);
            }

            value = Math.Clamp(value, setting.Slider.MinValue, setting.Slider.MaxValue);

            if ((double)setting.GetVariant() != value)
            {
                setting.SetVariant(value);
            }
            else
            {
                // Show the value in use in place of what was typed
                updateSlider(slider, lineEdit, value);
            }
        }

        double placeholder = 0;

        if (setting is SettingsItem<double>)
        {
            placeholder = (setting as SettingsItem<double>).DefaultValue;
        }
        else if (setting is SettingsItem<int>)
        {
            placeholder = (setting as SettingsItem<int>).DefaultValue;
        }

        lineEdit.PlaceholderText = placeholder.ToString("F4", CultureInfo.InvariantCulture);
        slider.Step = setting.Slider.Step;
        slider.MinValue = setting.Slider.MinValue;
        slider.MaxValue = setting.Slider.MaxValue;

        lineEdit.FocusExited += applyLineEdit;
        lineEdit.TextSubmitted += (_) =>
        {
            applyLineEdit();
        };
        slider.ValueChanged += value =>
        {
            if ((double)setting.GetVariant() != value)
            {
                setting.SetVariant(value);
            }
        };

        setting.Updated += (value) =>
        {
            updateSlider(slider, lineEdit, (double)value);
        };

        updateSlider(slider, lineEdit, (double)setting.GetVariant());
    }

    private static void updateSlider(HSlider slider, LineEdit lineEdit, double value)
    {
        value = Math.Round(value * 1000) / 1000;
        lineEdit.Text = value.ToString(CultureInfo.InvariantCulture);

        if (lineEdit.IsInsideTree())
        {
            lineEdit.ReleaseFocus();
        }

        slider.SetValueNoSignal(value);
    }

    private void setupInput(ISettingsItem setting, LineEdit lineEdit)
    {
        if (!setting.LineTranslation)
        {
            lineEdit.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            lineEdit.TooltipAutoTranslateMode = AutoTranslateModeEnum.Disabled;
        }

        void applyLineEdit()
        {
            string value = (lineEdit.Text == "" ? lineEdit.PlaceholderText : lineEdit.Text);

            if ((string)setting.GetVariant() != value)
            {
                setting.SetVariant(value);
            }
        }

        if (setting.Placeholder != "")
        {
            lineEdit.PlaceholderText = setting.Placeholder;
        }

        if (setting.KeyCapture)
        {
            // Keybind inputs record the next key press instead of typing; Escape cancels, Backspace restores the default
            lineEdit.Editable = false;
            lineEdit.SelectingEnabled = false;
            lineEdit.FocusMode = FocusModeEnum.All;
            lineEdit.MouseDefaultCursorShape = CursorShape.PointingHand;
            lineEdit.Alignment = HorizontalAlignment.Center;
            lineEdit.AnchorLeft = 0.7f;
            lineEdit.Flat = false;
            lineEdit.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            lineEdit.TooltipText = lineEdit.Tr("Click, then press a key. Backspace restores the default, Escape cancels.");
            lineEdit.AddThemeStyleboxOverride("read_only", keyBoxStyle(0.06f));
            lineEdit.AddThemeStyleboxOverride("normal", keyBoxStyle(0.06f));
            lineEdit.AddThemeStyleboxOverride("focus", keyBoxStyle(0.18f));
            lineEdit.AddThemeColorOverride("font_uneditable_color", Colors.White);
            lineEdit.FocusEntered += () => lineEdit.Text = lineEdit.Tr("Press a key...");
            lineEdit.FocusExited += () => lineEdit.Text = KeyLabel((string)setting.GetVariant());
            lineEdit.GuiInput += @event =>
            {
                if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    lineEdit.GrabFocus();
                    return;
                }

                if (!lineEdit.HasFocus() || @event is not InputEventKey { Pressed: true, Echo: false } key)
                {
                    return;
                }

                Key physical = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;

                if (physical == Key.Backspace)
                {
                    setting.Reset();
                }
                else if (physical != Key.Escape)
                {
                    setting.SetVariant(OS.GetKeycodeString(physical));
                }

                lineEdit.AcceptEvent();
                lineEdit.ReleaseFocus();
            };
        }
        else
        {
            lineEdit.FocusExited += applyLineEdit;
            lineEdit.TextSubmitted += (_) =>
            {
                applyLineEdit();
            };
        }

        setting.Updated += (value) =>
        {
            updateInput(lineEdit, setting.KeyCapture ? KeyLabel((string)value) : (string)value);
        };

        updateInput(lineEdit, setting.KeyCapture ? KeyLabel((string)setting.GetVariant()) : (string)setting.GetVariant());
    }

    private static readonly Dictionary<string, string> key_labels = new()
    {
        ["QuoteLeft"] = "` (Backtick)",
        ["Apostrophe"] = "' (Apostrophe)",
        ["Escape"] = "Esc",
        ["Minus"] = "-",
        ["Equal"] = "=",
        ["BracketLeft"] = "[",
        ["BracketRight"] = "]",
        ["Backslash"] = "\\",
        ["Semicolon"] = ";",
        ["Comma"] = ",",
        ["Period"] = ".",
        ["Slash"] = "/",
    };

    /// <summary>
    /// Readable name for a stored key name, e.g. QuoteLeft is shown as the backtick key
    /// </summary>
    public static string KeyLabel(string key) => key_labels.TryGetValue(key ?? "", out string label) ? label : key;

    private static StyleBoxFlat keyBoxStyle(float alpha) =>
        new()
        {
            BgColor = new(1, 1, 1, alpha),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ExpandMarginTop = -3,
            ExpandMarginBottom = -3,
        };

    private static void updateInput(LineEdit lineEdit, string input)
    {
        lineEdit.Text = input;

        if (lineEdit.IsInsideTree())
        {
            lineEdit.ReleaseFocus();
        }
    }

    private static void setupList(ISettingsItem setting, OptionButton optionButton)
    {
        optionButton.Visible = true;

        if (!setting.ListTranslation)
        {
            optionButton.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            optionButton.TooltipAutoTranslateMode = AutoTranslateModeEnum.Disabled;
        }

        foreach (Variant item in setting.List.Values)
        {
            optionButton.AddItem((string)item);
        }

        optionButton.ItemSelected += (id) =>
        {
            string oldVal = (string)setting.GetVariant();
            string newVal = (string)setting.List.Values[(int)id];

            if (oldVal != newVal)
            {
                setting.SetVariant(newVal);
            }
        };

        int getIndex()
        {
            int index = 0;

            foreach (string value in setting.List.Values.Select(v => (string)v))
            {
                if (value == (string)setting.List.SelectedValue)
                {
                    return index;
                }

                index++;
            }

            // A value missing from the list (e.g. from an older profile) shows no selection rather than an index past the end
            return -1;
        }

        setting.Updated += (_) =>
        {
            updateList(optionButton, getIndex());
        };

        updateList(optionButton, getIndex());
    }

    private static void updateList(OptionButton optionButton, int index)
    {
        optionButton.Selected = index;
    }

    private static void setupButton(SettingsButton setting, Button button)
    {
        button.Visible = true;
        button.Text = setting.Title;
        button.TooltipText = setting.Description;
        button.Visible = true;

        ulong lastPressedAt = 0;
        button.Pressed += () =>
        {
            ulong now = Time.GetTicksMsec();
            if (now - lastPressedAt < 250)
            {
                return;
            }

            lastPressedAt = now;
            setting.OnPressed?.Invoke();
        };
    }

    private static void setupColorPicker(ISettingsItem setting, Button button, ColorPicker picker, Button pickerHider)
    {
        button.TooltipText = setting.Description;
        Logger.Log(setting.GetVariant().ToString());
        picker.Color = (Color)setting.GetVariant();

        button.Pressed += () =>
        {
            picker.Visible = !picker.Visible;
            pickerHider.Visible = picker.Visible;
        };
        button.VisibilityChanged += () =>
        {
            picker.Visible = false;
            pickerHider.Visible = false;
        };
        pickerHider.Pressed += () =>
        {
            picker.Visible = false;
            pickerHider.Visible = false;
        };

        picker.ColorChanged += (col) =>
        {
            setting.SetVariant(col.ToHtml());
        };

        // A reset or profile switch changes the color without the picker. Skipped while the picker itself is the source,
        // since setting its color mid-drag would snap it to the stored 8-bit value and lose its hue at zero saturation.
        setting.Updated += value =>
        {
            if (picker.Color.ToHtml() != ((Color)value).ToHtml())
            {
                picker.Color = (Color)value;
            }
        };
    }

    public void RefreshList(ISettingsItem setting)
    {
        if (settingPanels[setting.Id].FindChild("OptionButton", true, false) is not OptionButton optionButton)
        {
            return;
        }

        optionButton.Clear();

        string current = setting.GetVariant().AsString();

        foreach (Variant item in setting.List.Values)
        {
            optionButton.AddItem(item.AsString());

            if (item.AsString() == current)
            {
                optionButton.Selected = optionButton.ItemCount - 1;
            }
        }
    }
}
