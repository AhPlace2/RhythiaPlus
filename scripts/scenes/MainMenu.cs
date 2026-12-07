using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class MainMenu : BaseScene
{
    public Panel CurrentMenu;
    public Panel LastMenu;

    public Panel HomeMenu;
    public Panel PlayMenu;
    public Panel TopBar;
    public JukeboxPanel Jukebox;
    public MapList MapList;
    public MapInfo MapInfo;

    private Panel menuHolder;
    private Node topBarButtonsContainer;
    private readonly Dictionary<Panel, Tween> menuTweens = [];

    public override void _Ready()
    {
        base._Ready();

        // Back from a map: show the song that keeps playing, or that nothing plays yet
        if (SoundManager.Song?.Playing == true && SoundManager.Map != null)
        {
            Discord.ListeningTo(SoundManager.Map);
        }
        else
        {
            Discord.InMenus();
        }

        menuHolder = GetNode<Panel>("Menus");

        HomeMenu = menuHolder.GetNode<Panel>("Home");
        PlayMenu = menuHolder.GetNode<Panel>("Play");
        LastMenu = HomeMenu;

        TopBar = GetNode<Panel>("TopBar");
        topBarButtonsContainer = TopBar.GetNode("MenuButtons");
        Jukebox = GetNode<JukeboxPanel>("JukeboxPanel");
        MapList = PlayMenu.GetNode<MapList>("MapList");
        MapInfo = PlayMenu.GetNode<MapInfo>("MapInfo");

        CurrentMenu = HomeMenu;

        AddChild(new NowPlayingPopup(this));

        Input.MouseMode = SettingsManager.Instance.Settings.UseCursorInMenus ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;

        addBrowseMenu();

        List<Node> menuButtons = [];
        menuButtons.AddRange(topBarButtonsContainer.GetChildren());

        foreach (var container in HomeMenu.GetNode("Buttons").GetChildren())
        {
            menuButtons.Add(container.GetChild<Button>(0));
        }

        foreach (Button button in menuButtons.Cast<Button>())
        {
            var menu = (Panel)menuHolder.FindChild(button.Name, false);

            if (menu != null)
            {
                button.Pressed += () => Transition(menu);
            }
        }

        int shortcut = 1;

        foreach (Button button in topBarMenuButtons())
        {
            button.TooltipText = button.Name == "Browse" ? $"Ctrl+{shortcut++} or Ctrl+B" : $"Ctrl+{shortcut++}";
        }

        RhythiaImport.OfferOnce();
    }

    /// <summary>
    /// Top bar buttons that open a menu, in display order
    /// </summary>
    private List<Button> topBarMenuButtons() =>
        [
            .. topBarButtonsContainer
                .GetChildren()
                .OfType<Button>()
                .Where(button => button.Visible && menuHolder.GetNodeOrNull<Panel>(button.Name.ToString()) != null),
        ];

    /// <summary>
    /// Ctrl+1..9 opens the matching top bar menu, Ctrl+B opens Browse, Ctrl+Tab / Ctrl+Shift+Tab cycle through them
    /// </summary>
    private bool handleMenuShortcut(InputEventKey key)
    {
        if (!key.IsCommandOrControlPressed() || key.AltPressed || SettingsMenu.Instance?.Shown == true)
        {
            return false;
        }

        List<Button> buttons = topBarMenuButtons();
        int index = -1;

        if (key.Keycode is >= Key.Key1 and <= Key.Key9)
        {
            index = (int)(key.Keycode - Key.Key1);
        }
        else if (key.Keycode == Key.B)
        {
            index = buttons.FindIndex(button => button.Name == "Browse");
        }
        else if (key.Keycode == Key.Tab)
        {
            int current = buttons.FindIndex(button => button.Name == CurrentMenu.Name);
            index = ((current + (key.ShiftPressed ? -1 : 1)) % buttons.Count + buttons.Count) % buttons.Count;
        }

        if (index < 0 || index >= buttons.Count)
        {
            return false;
        }

        Transition(menuHolder.GetNode<Panel>(buttons[index].Name.ToString()));

        return true;
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseButton && mouseButton.Pressed)
        {
            switch (mouseButton.ButtonIndex)
            {
                case MouseButton.Xbutton1:
                    Transition(HomeMenu);
                    break;
                case MouseButton.Xbutton2:
                    Transition(LastMenu);
                    break;
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed)
        {
            if (!key.Echo && handleMenuShortcut(key))
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            switch (key.Keycode)
            {
                case Key.Escape:
                    Transition(HomeMenu);
                    break;
            }
        }
    }

    public override void Load()
    {
        base.Load();

        DisplayServer.WindowSetVsyncMode(
            SettingsManager.Instance.Settings.VSyncMenus ? DisplayServer.VSyncMode.Adaptive : DisplayServer.VSyncMode.Disabled
        );

        SettingsManager.ReportMissingUserFolder();

        // Apply any map selection that was deferred while menu was off-tree (e.g. import from another scene)
        MapInfo.ApplyPendingSelection();

        MapInfo.InfoContainer?.Refresh();
        SceneManager.Space?.UpdateState(false);

        var map = MapManager.Selected.Value;

        if (map != null)
        {
            SceneManager.Space?.ShowMap(map);
        }

        SoundManager.RefreshMenuMusicPlayback();

        if (SettingsManager.Instance.Settings.AutoplayJukebox.Value && !SoundManager.Song.Playing && SoundManager.Map != null)
        {
            SoundManager.PlayJukebox(SoundManager.JukeboxIndex);
        }
    }

    public override void _Process(double delta)
    {
        if (Rhythia.Quitting && SoundManager.Song.VolumeDb > float.NegativeInfinity)
        {
            SoundManager.Song.VolumeDb = Mathf.Lerp(SoundManager.Song.VolumeDb, -80f, (float)delta * 2);
        }
    }

    /// <summary>
    /// Adds the rhythia.com browser menu and its top bar button
    /// </summary>
    private void addBrowseMenu()
    {
        var browse = new BrowseMenu
        {
            Name = "Browse",
            Visible = false,
            Modulate = new(1, 1, 1, 0),
        };

        if (menuHolder.GetNodeOrNull<Control>("Extras/Background") is Control background)
        {
            browse.AddChild(background.Duplicate());
        }

        menuHolder.AddChild(browse);

        // FindChild only matches owned nodes, so the menu button loop needs an owner to wire this menu
        browse.Owner = this;

        Button template = topBarButtonsContainer.GetNode<Button>("Extras");
        var button = (Button)template.Duplicate();

        button.Name = "Browse";
        button.Text = "Browse";
        button.Disabled = false;

        topBarButtonsContainer.AddChild(button);
        topBarButtonsContainer.MoveChild(button, template.GetIndex());
    }

    public new void Transition(Panel menu, bool instant = false)
    {
        if (CurrentMenu == menu)
        {
            return;
        }

        LastMenu = CurrentMenu;
        CurrentMenu = menu;

        topBarButtonsContainer.GetNode<Button>(new(LastMenu.Name)).Disabled = false;
        topBarButtonsContainer.GetNode<Button>(new(CurrentMenu.Name)).Disabled = true;

        double tweenTime = instant ? 0 : 0.15;

        // Capture the menus: on fast switching LastMenu/CurrentMenu change before the tweens finish
        Panel fadingMenu = LastMenu;
        Panel shownMenu = CurrentMenu;

        Tween outTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        replaceMenuTween(fadingMenu, outTween);
        outTween.TweenProperty(fadingMenu, "modulate", Color.Color8(255, 255, 255, 0), tweenTime);
        outTween.TweenCallback(
            Callable.From(() =>
            {
                if (CurrentMenu != fadingMenu)
                {
                    fadingMenu.Visible = false;
                }
            })
        );

        shownMenu.Visible = true;

        Tween inTween = CreateTween().SetTrans(Tween.TransitionType.Quad);
        replaceMenuTween(shownMenu, inTween);
        inTween.TweenProperty(shownMenu, "modulate", Color.Color8(255, 255, 255), tweenTime);

        SoundManager.RefreshMenuMusicPlayback();
    }

    /// <summary>
    /// Kills a menu's running fade so a stale fade-out can't hide it after it was shown again
    /// </summary>
    private void replaceMenuTween(Panel menu, Tween tween)
    {
        if (menuTweens.TryGetValue(menu, out Tween old) && IsInstanceValid(old))
        {
            old.Kill();
        }

        menuTweens[menu] = tween;
    }
}
