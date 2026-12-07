using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using util;

public partial class ScorePanel : Panel
{
    public Leaderboard.Score Score;

    public Button Button;

    private Label playerLabel;
    private Label scoreLabel;
    private Label accuracyLabel;
    private Label speedLabel;
    private Label timeLabel;
    private Label gradeLabel;
    private HBoxContainer modifiers;
    private TextureRect modifierTemplate;

    public override void _Ready()
    {
        Button = GetNode<Button>("Button");

        playerLabel = GetNode<Label>("Player");
        scoreLabel = GetNode<Label>("Score");
        accuracyLabel = GetNode<Label>("Accuracy");
        speedLabel = GetNode<Label>("Speed");
        timeLabel = GetNode<Label>("Time");
        gradeLabel = GetNode<Label>("Grade");
        modifiers = GetNode<HBoxContainer>("Modifiers");
        modifierTemplate = modifiers.GetNode<TextureRect>("ModifierTemplate");

        Panel buttonHover = Button.GetNode<Panel>("Hover");
        Label buttonLabel = buttonHover.GetNode<Label>("Label");

        void tweenHover(bool show)
        {
            string replayPath = $"{Constants.USER_FOLDER}/replays/{Score.AttemptID}.phxr";

            buttonLabel.Text = File.Exists(replayPath) ? "VIEW" : "REPLAY NOT FOUND";

            CreateTween()
                .SetEase(Tween.EaseType.Out)
                .SetTrans(Tween.TransitionType.Quart)
                .TweenProperty(buttonHover, "modulate", Color.Color8(255, 255, 255, (byte)(show ? 255 : 0)), 0.25);
        }

        Button.MouseEntered += () => tweenHover(true);
        Button.MouseExited += () => tweenHover(false);
        Button.Pressed += Replay;
    }

    public void Setup(Leaderboard.Score score)
    {
        Score = score;

        playerLabel.Text = score.Player;
        accuracyLabel.Text = $"{score.Accuracy:F2}%";
        speedLabel.Text = $"{score.Speed:F2}x";
        timeLabel.Text = util.String.FormatUnixTimePretty(Time.GetUnixTimeFromSystem(), score.Time);

        gradeLabel.Text = score.Grade;
        gradeLabel.Modulate = score.Qualifies ? Colors.White : new(1, 1, 1, 0.4f);

        if (score.OldValue > 0)
        {
            string old = util.String.PadMagnitude(score.OldValue);

            timeLabel.Text += $" · {I18n.Tr("converted")}";
            Button.TooltipText = score.Estimated
                ? I18n.Tr("Was {0} before the scoring changed. Estimated from the old score and accuracy, as there is no replay.", old)
                : I18n.Tr("Was {0} before the scoring changed. Counted again from the replay.", old);
        }
        else if (score.ScoringVersion < Scoring.VERSION)
        {
            timeLabel.Text += $" · {I18n.Tr("old scoring")}";
        }

        if (score.Qualifies)
        {
            scoreLabel.Text = util.String.PadMagnitude(score.Value);
        }
        else
        {
            scoreLabel.Text = $"{util.String.FormatTime(Math.Max(0, score.Progress) / 1000)} / {util.String.FormatTime(score.MapLength / 1000)}";
            scoreLabel.LabelSettings = scoreLabel.LabelSettings.Duplicate() as LabelSettings;
            scoreLabel.LabelSettings.FontColor = Color.Color8(160, 160, 160);
        }

        foreach (KeyValuePair<string, bool> entry in score.Modifiers)
        {
            if (entry.Value)
            {
                TextureRect mod = modifierTemplate.Duplicate() as TextureRect;
                mod.Texture = util.Misc.GetModIcon(entry.Key);
                mod.Visible = true;
                modifiers.AddChild(mod);
            }
        }
    }

    public void Replay()
    {
        string replayPath = $"{Constants.USER_FOLDER}/replays/{Score.AttemptID}.phxr";

        if (File.Exists(replayPath))
        {
            Replay replay = new(replayPath);
            var map = new Map { FolderPath = replay.MapFilePath };

            Game.Play(map, replay.Speed, replay.StartFrom, replay.CameraMode, replay.Modifiers, null, [replay]);
        }
    }
}
