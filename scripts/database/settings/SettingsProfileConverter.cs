using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Godot;
using Godot.Collections;

public class SettingsProfileConverter
{
    private static readonly int version = 1;

    public static string Serialize(SettingsProfile profile)
    {
        Dictionary data = new() { ["_Version"] = version };

        foreach (var property in typeof(SettingsProfile).GetProperties())
        {
            if (!property.CanRead)
            {
                continue;
            }

            if (property.GetValue(profile) is ISettingsItem item && item.SaveToDisk)
            {
                var value = item.GetVariant();

                switch (value.VariantType)
                {
                    case Variant.Type.Float:
                        data[property.Name] = Math.Round((float)value, 4);
                        break;
                    case Variant.Type.Color:
                        data[property.Name] = value.AsColor().ToHtml();
                        break;
                    default:
                        data[property.Name] = value;
                        break;
                }
            }
        }

        return Json.Stringify(data, "\t");
    }

    public static void Deserialize(string path, SettingsProfile profile)
    {
        Variant parsed = Json.ParseString(File.ReadAllText(path));

        // Bad JSON parses to null, which would cast to an empty dictionary and silently reset every setting
        if (parsed.VariantType != Variant.Type.Dictionary)
        {
            throw new InvalidDataException($"Settings file is not a JSON object ({path})");
        }

        Dictionary data = (Dictionary)parsed;

        foreach (var property in typeof(SettingsProfile).GetProperties())
        {
            object value = property.GetValue(profile);

            if (value is not ISettingsItem { SaveToDisk: true } item)
            {
                continue;
            }

            // Setting a value runs its side effects (skin reloads, window mode...). One of them throwing
            // must not stop the rest of the profile from loading, or the profile ends up a mix of the
            // previous profile's values and this one's, which the next save would then write to disk
            try
            {
                if (data.ContainsKey(property.Name))
                {
                    item.SetVariant(data[property.Name]);
                }
                else
                {
                    item.Reset();
                }
            }
            catch (Exception exception)
            {
                Logger.Log($"Could not apply setting {property.Name}: {exception.Message}", true);
            }
        }
    }
}
