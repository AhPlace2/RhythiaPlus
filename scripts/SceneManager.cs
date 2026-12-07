using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

public partial class SceneManager : Node
{
    private static SubViewportContainer backgroundContainer;

    private static SubViewport backgroundViewport;

    private static string activeScenePath;

    /// <summary>
    /// The scene change that is still fading out, and the scene it leads to
    /// </summary>
    private static Tween pendingLoad;
    private static BaseScene pendingScene;

    public static SceneManager Instance { get; private set; }

    public static Window Root;

    public static Dictionary<string, BaseScene> Scenes = [];

    public static BaseScene Scene;

    public static BaseSpace Space;

    public static Panel VolumePanel;
    public static Panel OffsetPanel;

    public override void _EnterTree()
    {
        Instance = this;
        Root = GetTree().Root;
        VolumePanel = GetNode<Panel>("Volume");
        OffsetPanel = GetNode<Panel>("Offset");
    }

    public override void _Ready()
    {
        backgroundContainer = GetNode<SubViewportContainer>("Background");
        backgroundViewport = backgroundContainer.GetNode<SubViewport>("SubViewport");

        UiScale.Follow(Root);
        UpdateRenderScale((float)SettingsManager.Instance.Settings.RenderScale.Value / 100);
        Root.SizeChanged += fitBackground;
        fitBackground();

        if (!Rhythia.TempMode)
        {
            Load("res://scenes/loading.tscn");
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete)
        {
            var skin = SkinManager.Instance?.Skin;

            util.Misc.FreeDetached([.. Scenes.Values, pendingScene, Space, skin?.GameSpace, skin?.MenuSpace]);
            Scenes.Clear();
        }
    }

    /// <summary>
    /// Keeps the background drawn at the window's real resolution: a viewport container's picture is only as sharp as
    /// its own size, which the UI scale makes smaller than the window
    /// </summary>
    private static void fitBackground()
    {
        backgroundContainer.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        backgroundContainer.Position = Vector2.Zero;
        backgroundContainer.Size = Root.Size;
        backgroundContainer.Scale = Vector2.One / UiScale.Factor;
    }

    /// <summary>
    /// Draws the 3D picture at a part of the window's resolution, from 0 to 1. Systems decide themselves how large a
    /// fullscreen window is, so this is what a lower fullscreen resolution does here.
    /// </summary>
    public static void UpdateRenderScale(float scale)
    {
        Root?.Scaling3DScale = scale;
        backgroundViewport?.Scaling3DScale = scale;
    }

    /// <summary>
    /// Waits until the main menu is on screen. Call on the main thread, where it also continues.
    /// </summary>
    public static async Task MenuShown()
    {
        while (Scene is not MainMenu)
        {
            await Task.Delay(250);
        }
    }

    public static void ReloadCurrentScene()
    {
        Load(activeScenePath, true);
    }

    /// <summary>
    /// Changes to the scene at <paramref name="path"/>. The latest call wins: a change that is still fading out is dropped
    /// </summary>
    public static void Load(string path, bool skipTransition = false)
    {
        bool isSceneLoaded = Scenes.TryGetValue(path, out BaseScene loadedScene);
        var newScene = isSceneLoaded ? loadedScene : (BaseScene)ResourceLoader.Load<PackedScene>(path).Instantiate();

        //         temp solution until these scenes are non-static
        if (!isSceneLoaded && newScene.Name != "SceneResults")
        {
            Scenes[path] = newScene;
        }

        dropPendingLoad(newScene);

        var outTween = Instance.CreateTween().SetTrans(Tween.TransitionType.Quad);
        pendingLoad = outTween;
        pendingScene = newScene;

        if (Scene != null)
        {
            outTween.TweenProperty(Scene.Transition, "self_modulate", Color.FromHtml("ffffffff"), skipTransition ? 0 : 0.25);
        }

        outTween.TweenCallback(
            Callable.From(() =>
            {
                pendingLoad = null;
                pendingScene = null;

                removeScene(Scene);
                Rhythia.SaveProgress();

                activeScenePath = path;
                Scene = newScene;

                addScene(newScene);

                newScene.Transition.SelfModulate = Color.FromHtml("ffffffff");
                Instance
                    .CreateTween()
                    .SetTrans(Tween.TransitionType.Quad)
                    .TweenProperty(newScene.Transition, "self_modulate", Color.FromHtml("ffffff00"), skipTransition ? 0 : 0.25);
            })
        );
    }

    private static void dropPendingLoad(BaseScene newScene)
    {
        pendingLoad?.Kill();

        if (pendingScene != null && pendingScene != newScene)
        {
            // Normally reset when the game scene loads, which now won't happen
            if (pendingScene is Game)
            {
                Game.StartQueued = false;
                VideoBackground.ClosePrepared();
            }

            // Not kept in Scenes, so nothing else would free it
            if (!Scenes.ContainsValue(pendingScene))
            {
                pendingScene.Free();
            }
        }

        pendingLoad = null;
        pendingScene = null;
    }

    private static void addScene(BaseScene scene, bool updateSpace = true)
    {
        if (scene == null || scene.GetParent() == Instance)
        {
            return;
        }

        if (updateSpace)
        {
            addSpace(scene.GetSpace(), scene.AddSpaceAsChild);
        }

        Instance.AddChild(scene);
        scene.Load();
    }

    private static void removeScene(BaseScene scene, bool updateSpace = true)
    {
        if (scene == null || scene.GetParent() != Instance)
        {
            return;
        }

        scene.Unload();
        Instance.RemoveChild(scene);

        // also temp
        if (scene.Name == "SceneResults")
        {
            scene.QueueFree();
        }

        if (updateSpace)
        {
            removeSpace();
        }
    }

    private static void addSpace(BaseSpace space, bool addToScene = false)
    {
        if (space == null || space.GetParent() == backgroundViewport)
        {
            return;
        }

        if (addToScene)
        {
            Scene.AddChild(space);
            Scene.MoveChild(space, 0);
        }
        else
        {
            backgroundViewport.AddChild(space);
        }

        space.Load();

        backgroundContainer.Visible = !addToScene;
        Space = space;
    }

    private static void removeSpace()
    {
        if (Space == null)
        {
            return;
        }

        Space.GetParent().RemoveChild(Space);

        // A skin reload replaces the skin's spaces; the old one is no longer used anywhere
        var skin = SkinManager.Instance.Skin;

        if (Space != skin.GameSpace && Space != skin.MenuSpace)
        {
            Space.QueueFree();
        }

        Space = null;
    }
}
