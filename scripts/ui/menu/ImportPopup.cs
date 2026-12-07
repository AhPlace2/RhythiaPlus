using System.Collections.Generic;
using System.Linq;
using Godot;
using util;

/// <summary>
/// Import menu: pick map files from disk, or paste Discord attachment links to download and install them
/// </summary>
public partial class ImportPopup : PopupPanel
{
    private static ImportPopup instance;

    private FileDialog fileDialog;
    private TextEdit linksEdit;
    private Label statusLabel;
    private Button installButton;
    private bool busy;

    public static void Open(FileDialog fileDialog)
    {
        if (!IsInstanceValid(instance))
        {
            instance = new ImportPopup();
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(instance);
        }

        instance.fileDialog = fileDialog;
        instance.prefillFromClipboard();
        instance.PopupCentered(new(620, 380));
        instance.linksEdit.GrabFocus();
    }

    public override void _Ready()
    {
        VBoxContainer list = PopupStyle.Setup(this);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        list.AddChild(header);

        header.AddChild(new Label { Text = "Import Maps", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        header.AddChild(PopupStyle.Button("Choose Files...", chooseFiles, "Pick .sspm, .phxm, .rhm, .txt or .zip files from your computer"));

        list.AddChild(new Label { Text = "Or paste Discord links to maps or .zip map packs (one or more):" });

        linksEdit = new TextEdit
        {
            PlaceholderText = "https://cdn.discordapp.com/attachments/.../map.sspm?ex=...",
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            ScrollFitContentHeight = false,
            CustomMinimumSize = new(0, 150),
        };
        linksEdit.TextChanged += updateState;
        list.AddChild(linksEdit);

        statusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(1, 1, 1, 0.7f),
            CustomMinimumSize = new(0, 20),
        };
        list.AddChild(statusLabel);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 6);
        list.AddChild(buttons);

        buttons.AddChild(PopupStyle.Button("Paste", paste, "Paste links from the clipboard"));
        installButton = PopupStyle.Button("Download & Install", install);
        buttons.AddChild(installButton);
        buttons.AddChild(PopupStyle.Button("Close", Hide));

        updateState();
    }

    private void chooseFiles()
    {
        Hide();
        fileDialog?.Show();
    }

    private void paste()
    {
        string clipboard = DisplayServer.ClipboardGet();

        if (string.IsNullOrWhiteSpace(clipboard))
        {
            return;
        }

        linksEdit.Text = string.IsNullOrWhiteSpace(linksEdit.Text) ? clipboard.Trim() : $"{linksEdit.Text.TrimEnd()}\n{clipboard.Trim()}";
        updateState();
    }

    private void prefillFromClipboard()
    {
        if (busy || !string.IsNullOrWhiteSpace(linksEdit.Text))
        {
            return;
        }

        List<string> links = MapLinkImport.FindLinks(DisplayServer.ClipboardGet()).Where(MapLinkImport.IsAllowedLink).ToList();

        if (links.Count > 0)
        {
            linksEdit.Text = string.Join("\n", links);
        }

        updateState();
    }

    private void updateState()
    {
        if (busy)
        {
            return;
        }

        List<string> links = MapLinkImport.FindLinks(linksEdit.Text);
        int allowed = links.Count(MapLinkImport.IsAllowedLink);
        int other = links.Count - allowed;

        installButton.Disabled = allowed == 0;
        installButton.Text = allowed > 1 ? $"Download & Install ({allowed})" : "Download & Install";

        statusLabel.Text =
            other > 0
                ? I18n.TrN(
                    "{0} link is not a Discord attachment and will be skipped",
                    "{0} links are not Discord attachments and will be skipped",
                    other,
                    other
                )
                : "";
    }

    private async void install()
    {
        List<string> links = MapLinkImport.FindLinks(linksEdit.Text).Where(MapLinkImport.IsAllowedLink).ToList();

        if (busy || links.Count == 0)
        {
            return;
        }

        busy = true;
        installButton.Disabled = true;
        linksEdit.Editable = false;

        MapLinkImport.Result result = await MapLinkImport.ImportLinks(
            links,
            text =>
            {
                if (IsInstanceValid(statusLabel))
                {
                    statusLabel.Text = text;
                }
            }
        );

        busy = false;

        if (!IsInstanceValid(this))
        {
            return;
        }

        linksEdit.Editable = true;

        if (result.Errors.Count == 0)
        {
            linksEdit.Text = "";
            statusLabel.Text = I18n.TrN("Installed {0} map", "Installed {0} maps", result.Files, result.Files);
            installButton.Disabled = true;
            Hide();
            return;
        }

        // Keep only the failed links so they can be fixed and retried
        linksEdit.Text = string.Join("\n", result.FailedLinks);
        updateState();
        statusLabel.Text = string.Join("\n", result.Errors);

        foreach (string error in result.Errors)
        {
            _ = ToastNotification.Notify(error, 2, autoTraslate: false);
        }
    }
}
