using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Godot;

namespace util;

public class String
{
    public static string FormatTime(double seconds, bool padMinutes = false)
    {
        bool negative = seconds < 0;

        int minutes = (int)Mathf.Floor(Math.Abs(seconds) / 60);
        seconds = (int)Math.Floor(Math.Abs(seconds) % 60);

        return $"{(negative ? "-" : "")}{(padMinutes ? minutes.ToString("D2", CultureInfo.CurrentCulture) : minutes)}:{seconds.ToString("00", CultureInfo.CurrentCulture)}";
    }

    public static string FormatUnixTimePretty(double now, double time)
    {
        double seconds,
            minutes,
            hours,
            days;
        double difference = now - time;
        bool future = difference < 0;

        // count the units on the absolute difference so future times reach the "in {0} ..." strings
        seconds = Math.Floor(Math.Abs(difference));
        minutes = Math.Floor(seconds / 60);
        hours = Math.Floor(minutes / 60);
        days = Math.Floor(hours / 24);

        if (days > 0)
        {
            return formatTimeString(days, future, "{0} day ago", "{0} days ago", "in {0} day", "in {0} days");
        }
        else if (hours > 0)
        {
            return formatTimeString(hours, future, "{0} hour ago", "{0} hours ago", "in {0} hour", "in {0} hours");
        }
        if (minutes > 0)
        {
            return formatTimeString(minutes, future, "{0} minute ago", "{0} minutes ago", "in {0} minute", "in {0} minutes");
        }
        if (seconds > 0)
        {
            return formatTimeString(seconds, future, "{0} second ago", "{0} seconds ago", "in {0} second", "in {0} seconds");
        }

        return I18n.Tr("just now");
    }

    public static string PadMagnitude(double value)
    {
        return value.ToString("N0", CultureInfo.CurrentCulture);
    }

    private static readonly ConcurrentDictionary<int, Regex> zalgo_regexes = new();

    public static string SanitizeZalgo(string input, int limit = 3)
    {
        limit = Math.Max(0, limit);

        var zalgoSpamRegex = zalgo_regexes.GetOrAdd(limit, l => new Regex("\\p{M}{" + (l + 1) + ",}", RegexOptions.Compiled));

        // keep the first `limit` marks of each run
        return zalgoSpamRegex.Replace(input, match => match.Value[..limit]);
    }

    private static readonly Regex ansi_escape_regex = new("\u001B(?:\\[[0-?]*[ -/]*[@-~]|[@-Z\\\\-_])", RegexOptions.Compiled);
    private static readonly Regex line_break_regex = new("[\\r\\n\\t\\v\\f]+", RegexOptions.Compiled);
    private static readonly Regex control_char_regex = new("\\p{Cc}", RegexOptions.Compiled);

    /// <summary>
    /// Removes ANSI escape sequences and control characters (line breaks become spaces) so text renders on a single line
    /// </summary>
    public static string SanitizeControlCharacters(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        string output = ansi_escape_regex.Replace(input, "");
        output = line_break_regex.Replace(output, " ");
        output = control_char_regex.Replace(output, "");

        return output.Trim();
    }

    public static string SanitizeBBCode(string input)
    {
        return input.Replace("[", "[lb]");
    }

    private static readonly Regex bbcode_tag_regex = new("\\[(/?)([a-z_]+)([^\\[\\]]*)\\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Purely cosmetic tags; anything else (url, img, hint, etc.) is escaped so map metadata can't load resources or add links
    private static readonly HashSet<string> allowed_bbcode_tags =
    [
        "b",
        "i",
        "u",
        "s",
        "color",
        "bgcolor",
        "fgcolor",
        "outline_size",
        "outline_color",
        "wave",
        "tornado",
        "shake",
        "fade",
        "rainbow",
        "pulse",
    ];

    /// <summary>
    /// Removes all BBCode tags, leaving the plain text
    /// </summary>
    public static string StripBBCode(string input)
    {
        return string.IsNullOrEmpty(input) ? input : bbcode_tag_regex.Replace(input, "");
    }

    /// <summary>
    /// Keeps allowed cosmetic BBCode tags and escapes everything else, closing any tags left open
    /// </summary>
    public static string SanitizeBBCodeAllowlist(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var output = new StringBuilder();
        var openTags = new Stack<string>();
        int last = 0;

        foreach (Match match in bbcode_tag_regex.Matches(input))
        {
            output.Append(SanitizeBBCode(input[last..match.Index]));
            last = match.Index + match.Length;

            bool closing = match.Groups[1].Value == "/";
            string tag = match.Groups[2].Value.ToLowerInvariant();

            if (!allowed_bbcode_tags.Contains(tag) || (closing && (openTags.Count == 0 || openTags.Peek() != tag)))
            {
                output.Append(SanitizeBBCode(match.Value));
                continue;
            }

            if (closing)
            {
                openTags.Pop();
                output.Append("[/").Append(tag).Append(']');
            }
            else
            {
                openTags.Push(tag);
                output.Append('[').Append(tag).Append(match.Groups[3].Value).Append(']');
            }
        }

        output.Append(SanitizeBBCode(input[last..]));

        while (openTags.Count > 0)
        {
            output.Append("[/").Append(openTags.Pop()).Append(']');
        }

        return output.ToString();
    }

    private static string formatTimeString(
        double units,
        bool future,
        string pastSingular,
        string pastPlural,
        string futureSingular,
        string futurePlural
    )
    {
        string formatted = future ? I18n.TrN(futureSingular, futurePlural, (int)units) : I18n.TrN(pastSingular, pastPlural, (int)units);

        return string.Format(I18n.LocaleCulture, formatted, PadMagnitude(units));
    }
}
