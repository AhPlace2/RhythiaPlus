using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Map list filter popup, built in code and attached to the play menu's filter button
/// </summary>
public partial class FilterMenuButton : Button
{
    private PanelContainer panel;
    private readonly Dictionary<int, Button> difficultyButtons = [];
    private SpinBox minLength;
    private SpinBox maxLength;
    private CheckBox favoritesOnly;
    private CheckBox hideExplicit;
    private OptionButton played;
    private OptionButton collection;
    private LineEdit collectionName;
    private readonly List<string> collectionValues = [];
    private bool updating = false;

    public override void _Ready()
    {
        Disabled = false;
        ToggleMode = true;
        TooltipText = "Filters";

        buildPanel();

        Toggled += toggled =>
        {
            if (toggled)
            {
                refresh();
            }

            panel.Visible = toggled;
        };

        // Scenes are cached: the menu leaves the tree for every song and comes back, but _Ready runs only once
        MapFilters.Changed += updateIndicator;
        TreeEntered += () => MapFilters.Changed += updateIndicator;
        TreeExiting += () => MapFilters.Changed -= updateIndicator;

        // Moving or deleting the last map of the filtered collection would otherwise leave an empty list
        MapManager.MapUpdated += _ => MapFilters.ResetMissingCollection();
        MapManager.MapDeleted += _ => MapFilters.ResetMissingCollection();

        updateIndicator();
    }

    public override void _Input(InputEvent @event)
    {
        if (!ButtonPressed || @event is not InputEventMouseButton mouseButton || !mouseButton.Pressed)
        {
            return;
        }

        if (played.GetPopup().Visible || collection.GetPopup().Visible)
        {
            return;
        }

        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 buttonRect = GetGlobalRect();

        if (!panelRect.HasPoint(mouseButton.Position) && !buttonRect.HasPoint(mouseButton.Position))
        {
            ButtonPressed = false;
        }
    }

    private void buildPanel()
    {
        panel = new PanelContainer
        {
            Visible = false,
            ZIndex = 1,
            CustomMinimumSize = new(280, 0),
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1,
            AnchorBottom = 1,
            OffsetTop = 4,
            GrowHorizontal = GrowDirection.Both,
        };

        panel.AddThemeStyleboxOverride(
            "panel",
            new StyleBoxFlat
            {
                BgColor = new(0, 0, 0, 0.878f),
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4,
                CornerRadiusBottomLeft = 4,
                CornerRadiusBottomRight = 4,
                ContentMarginLeft = 8,
                ContentMarginRight = 8,
                ContentMarginTop = 8,
                ContentMarginBottom = 8,
            }
        );

        AddChild(panel);

        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 6);
        panel.AddChild(list);

        // Difficulty

        list.AddChild(header("Difficulty"));

        var difficulties = new HFlowContainer();
        difficulties.AddThemeConstantOverride("h_separation", 4);
        difficulties.AddThemeConstantOverride("v_separation", 4);
        list.AddChild(difficulties);

        for (int i = 0; i < Constants.DIFFICULTIES.Length; i++)
        {
            int index = i;
            var button = new Button
            {
                Text = Constants.DIFFICULTIES[i],
                ToggleMode = true,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };

            button.AddThemeColorOverride("font_pressed_color", Constants.DIFFICULTY_COLORS[i]);
            button.AddThemeColorOverride("font_hover_pressed_color", Constants.DIFFICULTY_COLORS[i]);
            button.Toggled += toggled =>
            {
                if (updating)
                {
                    return;
                }

                if (toggled)
                {
                    MapFilters.Difficulties.Add(index);
                }
                else
                {
                    MapFilters.Difficulties.Remove(index);
                }

                MapFilters.NotifyChanged();
            };

            difficultyButtons[i] = button;
            difficulties.AddChild(button);
        }

        // Length

        list.AddChild(header("Length (seconds, 0 = any)"));

        var lengthRow = new HBoxContainer();
        lengthRow.AddThemeConstantOverride("separation", 6);
        list.AddChild(lengthRow);

        minLength = lengthSpinBox("Min");
        maxLength = lengthSpinBox("Max");
        lengthRow.AddChild(minLength);
        lengthRow.AddChild(maxLength);

        minLength.ValueChanged += value =>
        {
            if (!updating)
            {
                MapFilters.MinLength = (int)value;
                MapFilters.NotifyChanged();
            }
        };
        maxLength.ValueChanged += value =>
        {
            if (!updating)
            {
                MapFilters.MaxLength = (int)value;
                MapFilters.NotifyChanged();
            }
        };

        // Toggles

        favoritesOnly = checkBox("Favorites only");
        favoritesOnly.Toggled += toggled =>
        {
            if (!updating)
            {
                MapFilters.FavoritesOnly = toggled;
                MapFilters.NotifyChanged();
            }
        };
        list.AddChild(favoritesOnly);

        hideExplicit = checkBox("Hide explicit maps");
        hideExplicit.Toggled += toggled =>
        {
            if (!updating)
            {
                MapFilters.HideExplicit = toggled;
                MapFilters.NotifyChanged();
            }
        };
        list.AddChild(hideExplicit);

        // Played

        list.AddChild(header("Play status"));

        played = new OptionButton { FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
        played.AddItem("Any", (int)MapFilters.PlayedFilter.Any);
        played.AddItem("Played", (int)MapFilters.PlayedFilter.Played);
        played.AddItem("Unplayed", (int)MapFilters.PlayedFilter.Unplayed);
        played.ItemSelected += index =>
        {
            if (!updating)
            {
                MapFilters.Played = (MapFilters.PlayedFilter)played.GetItemId((int)index);
                MapFilters.NotifyChanged();
            }
        };
        list.AddChild(played);

        // Collections

        list.AddChild(header("Collection"));

        collection = new OptionButton { FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
        collection.ItemSelected += index =>
        {
            if (updating)
            {
                return;
            }

            MapFilters.Collection = collectionValues[(int)index];
            MapFilters.NotifyChanged();
        };
        list.AddChild(collection);

        var assignRow = new HBoxContainer();
        assignRow.AddThemeConstantOverride("separation", 6);
        list.AddChild(assignRow);

        collectionName = new LineEdit { PlaceholderText = "Collection name", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        assignRow.AddChild(collectionName);

        var assign = new Button
        {
            Text = "Set for map",
            TooltipText = "Move the selected map into this collection (empty removes it)",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        assign.Pressed += assignCollection;
        collectionName.TextSubmitted += _ => assignCollection();
        assignRow.AddChild(assign);

        // Reset

        var reset = new Button
        {
            Text = "Reset filters",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        reset.Pressed += () =>
        {
            MapFilters.Reset();
            refresh();
        };
        list.AddChild(reset);
    }

    private void assignCollection()
    {
        Map map = Lobby.Map;

        if (map == null || map.Ephemeral)
        {
            _ = ToastNotification.Notify("Select a map first", 1);
            return;
        }

        string name = util.String.SanitizeControlCharacters(collectionName.Text ?? "").Trim();

        map.Collection = name;
        MapManager.Update(map);

        if (name == "")
        {
            _ = ToastNotification.Notify("Removed map from its collection");
        }
        else
        {
            _ = ToastNotification.Notify(string.Format(util.I18n.LocaleCulture, util.I18n.Tr("Added map to {0}"), name), 0, true, false);
        }

        refresh();
    }

    /// <summary>
    /// Syncs the controls with <see cref="MapFilters"/>
    /// </summary>
    private void refresh()
    {
        MapFilters.ResetMissingCollection();

        updating = true;

        foreach ((int index, Button button) in difficultyButtons)
        {
            button.ButtonPressed = MapFilters.Difficulties.Contains(index);
        }

        minLength.Value = MapFilters.MinLength;
        maxLength.Value = MapFilters.MaxLength;
        favoritesOnly.ButtonPressed = MapFilters.FavoritesOnly;
        hideExplicit.ButtonPressed = MapFilters.HideExplicit;
        played.Select(played.GetItemIndex((int)MapFilters.Played));

        collection.Clear();
        collectionValues.Clear();
        addCollectionItem("All maps", null);
        addCollectionItem("No collection", "");

        foreach (string name in MapFilters.GetCollections())
        {
            addCollectionItem(name, name);
        }

        int selected = 0;

        for (int i = 0; i < collection.ItemCount; i++)
        {
            if (collectionValues[i] == MapFilters.Collection)
            {
                selected = i;
                break;
            }
        }

        collection.Select(selected);

        if (Lobby.Map != null && !collectionName.HasFocus())
        {
            collectionName.Text = Lobby.Map.Collection ?? "";
        }

        updating = false;
    }

    private void addCollectionItem(string text, string value)
    {
        collection.AddItem(text);
        collectionValues.Add(value);
    }

    private void updateIndicator()
    {
        Color color = MapFilters.IsActive ? new(0x5cc8ffff) : Colors.White;

        AddThemeColorOverride("icon_normal_color", color);
        AddThemeColorOverride("icon_hover_color", color);
        AddThemeColorOverride("icon_pressed_color", color);
        AddThemeColorOverride("icon_hover_pressed_color", color);
    }

    private static Label header(string text)
    {
        var label = new Label { Text = text, Modulate = new(1, 1, 1, 0.7f) };
        label.AddThemeFontSizeOverride("font_size", 13);

        return label;
    }

    private static CheckBox checkBox(string text) =>
        new()
        {
            Text = text,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };

    private static SpinBox lengthSpinBox(string prefix) =>
        new()
        {
            Prefix = prefix,
            MinValue = 0,
            MaxValue = 3600,
            Step = 5,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
}
