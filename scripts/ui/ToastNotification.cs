using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using util;

public partial class ToastNotification : Node
{
    public static ToastNotification Instance;

    private static readonly PackedScene template = GD.Load<PackedScene>("res://prefabs/notification.tscn");

    private static float maxToastWidth = 620f;

    private static int toastNextId = 0;

    private static readonly List<PanelContainer> toasts = [];

    private static readonly Dictionary<PanelContainer, Task> activetweens = [];

    public override void _Ready()
    {
        Instance = this;
    }

    /// <param name="onClick">Makes the toast clickable: clicking it runs this and dismisses the toast</param>
    public static async Task Notify(string message, int severity = 0, bool multilineWrap = true, bool autoTraslate = true, Action onClick = null)
    {
        // Imports and the map cache report from worker threads; toasts add nodes and share static
        // lists with the main thread, so run them there
        if (OS.GetThreadCallerId() != OS.GetMainThreadId())
        {
            // In a block, so that the task is not returned: Godot can't convert one
            Callable
                .From(() =>
                {
                    _ = Notify(message, severity, multilineWrap, autoTraslate, onClick);
                })
                .CallDeferred();
            return;
        }

        if (SceneManager.Scene == null)
        {
            return;
        }

        // "Hide Notifications" hides routine (severity 0) toasts; warnings, errors and clickable toasts still show
        if (severity <= 0 && onClick == null && SettingsManager.Instance?.Settings?.HideNotifications.Value == true)
        {
            return;
        }

        PanelContainer notification = template.Instantiate<PanelContainer>();
        SceneManager.Scene.AddChild(notification);
        Color color = new();
        notification.Visible = true;
        notification.Name = $"NotificationToast_{toastNextId++}";
        toasts.Add(notification);

        // Scenes are kept when they are left. A toast would wait in there and block the way for new ones
        notification.TreeExiting += () =>
        {
            toasts.Remove(notification);
            activetweens.Remove(notification);
            notification.QueueFree();
        };

        string trMessage = autoTraslate ? I18n.Tr(message) : message;

        switch (Math.Clamp(severity, 0, 2))
        {
            case 0:
                color = Color.Color8(0, 255, 0);
                break;
            case 1:
                color = Color.Color8(255, 255, 0);
                break;
            case 2:
                color = Color.Color8(255, 0, 0);
                break;
        }

        Label label = notification.GetNode<Label>("HBoxContainer/Label");
        label.Text = multilineWrap
            ? calculateMultilineWrap(maxToastWidth, trMessage, label.GetThemeFont("font"), label.GetThemeFontSize("font_size"))
            : trMessage;

        notification.GetNode<ColorRect>("HBoxContainer/Severity").Color = color;
        notification.ResetSize();
        // Sit above the jukebox bar in the menu so the toast is not lost in the spectrum
        float bottom = SceneManager.Scene is MainMenu mainMenu ? mainMenu.Jukebox.Size.Y : 0;
        notification.Position += Vector2.Up * (notification.Size.Y + 8 + bottom);

        float height = notification.Size.Y + 8;

        foreach (PanelContainer toastPanel in toasts.Where(toast => toast != notification).ToArray())
        {
            _ = queueTween(
                () =>
                {
                    Tween upTween = toastPanel.CreateTween();
                    upTween
                        .TweenProperty(toastPanel, "position", toastPanel.Position + Vector2.Up * height, 0.15)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.InOut);
                    return upTween;
                },
                toastPanel
            );
        }

        _ = queueTween(
            () =>
            {
                Tween inTween = notification.CreateTween();
                inTween
                    .TweenProperty(notification, "position", notification.Position + Vector2.Left * (notification.Size.X + 8), 0.8)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                return inTween;
            },
            notification
        );

        TaskCompletionSource clicked = new();

        if (onClick != null)
        {
            makeClickable(notification, onClick, clicked);
        }

        // Clickable toasts stay a little longer so there is time to reach them
        await Task.WhenAny(wait(onClick != null ? 8 : 6), clicked.Task);

        if (!toasts.Contains(notification))
        {
            return;
        }

        _ = queueTween(
            () =>
            {
                Tween outTween = notification.CreateTween();
                outTween
                    .TweenProperty(notification, "position", notification.Position + Vector2.Right * (notification.Size.X + 8), 0.8)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                outTween.TweenCallback(Callable.From(notification.QueueFree));
                return outTween;
            },
            notification
        );
    }

    private static async Task wait(double seconds) => await Instance.ToSignal(Instance.GetTree().CreateTimer(seconds), "timeout");

    private static void makeClickable(PanelContainer notification, Action onClick, TaskCompletionSource clicked)
    {
        notification.MouseFilter = Control.MouseFilterEnum.Stop;
        notification.MouseDefaultCursorShape = Control.CursorShape.PointingHand;

        foreach (Control child in notification.FindChildren("*", "Control", true, false).Cast<Control>())
        {
            child.MouseFilter = Control.MouseFilterEnum.Ignore;
        }

        var style = (StyleBoxFlat)notification.GetThemeStylebox("panel").Duplicate();
        Color normal = style.BgColor;
        notification.AddThemeStyleboxOverride("panel", style);
        notification.MouseEntered += () => style.BgColor = new(normal.R + 0.15f, normal.G + 0.15f, normal.B + 0.15f, Math.Min(1, normal.A + 0.25f));
        notification.MouseExited += () => style.BgColor = normal;

        notification.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && !clicked.Task.IsCompleted)
            {
                notification.AcceptEvent();
                notification.MouseFilter = Control.MouseFilterEnum.Ignore;
                clicked.TrySetResult();
                onClick();
            }
        };
    }

    private static async Task queueTween(Func<Tween> tween, PanelContainer toast)
    {
        Task previousTweenTask = activetweens.TryGetValue(toast, out Task current) ? current : Task.CompletedTask;
        TaskCompletionSource taskCompletionSource = new TaskCompletionSource();
        activetweens[toast] = taskCompletionSource.Task;

        await previousTweenTask;

        if (!IsInstanceValid(toast) || !toast.IsInsideTree())
        {
            taskCompletionSource.SetResult();
            return;
        }

        Tween nextTween = tween();
        nextTween.Play();

        // A tween dies with its toast without finishing
        TaskCompletionSource done = new();
        nextTween.Finished += () => done.TrySetResult();
        toast.TreeExiting += () => done.TrySetResult();
        await done.Task;

        taskCompletionSource.SetResult();
    }

    private static string calculateMultilineWrap(float maxWidth, string text, Font font, int fontSize)
    {
        string[] words = text.Split(" ");
        List<string> normalizedWords = [];

        float lineWidth = 0f;

        for (int i = 0; i < words.Length; i++)
        {
            float wordWidth = font.GetStringSize(words[i], HorizontalAlignment.Left, -1, fontSize).X;

            // A first word that is too long has no line to break before it
            if (normalizedWords.Count > 0 && lineWidth + wordWidth > maxWidth)
            {
                normalizedWords[^1] = "\n";
                lineWidth = 0f;
            }

            lineWidth += wordWidth;
            normalizedWords.Add(words[i]);
            normalizedWords.Add(" ");
        }

        return string.Join("", normalizedWords);
    }
}
