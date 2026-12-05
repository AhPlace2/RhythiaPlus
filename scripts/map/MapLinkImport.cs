using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using util;
using HttpClient = System.Net.Http.HttpClient;

/// <summary>
/// Imports maps from pasted Discord attachment links and from .zip map packs
/// </summary>
public static partial class MapLinkImport
{
    private const int connect_timeout_seconds = 30;
    private const int stall_timeout_seconds = 30;
    private const long max_download_bytes = 1L << 30;
    private const long max_extracted_bytes = 4L << 30;

    // Maps without audio (.txt) can't come out of a pack, and packs often carry readme .txt files
    private static readonly string[] archive_map_exts = ["phxm", "sspm", "rhm"];

    private static readonly HttpClient http = createHttpClient();

    private static string tempRoot => Path.Combine(Constants.USER_FOLDER, "cache", "link_import");

    public record Result(int Files, List<string> Errors, List<string> FailedLinks);

    /// <summary>
    /// Every http(s) link in the text, in order, without duplicates
    /// </summary>
    public static List<string> FindLinks(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        return LinkRegex()
            .Matches(text)
            .Select(match => match.Value.TrimEnd('>', ')', ']', ',', '.', '"', '\''))
            .Distinct()
            .ToList();
    }

    public static bool IsAllowedLink(string link) => Uri.TryCreate(link, UriKind.Absolute, out Uri uri) && isAllowedHost(uri);

    /// <summary>
    /// Downloads each link, unpacks .zip packs, then imports every map found
    /// </summary>
    /// <param name="progress">Called on the main thread with a short status line</param>
    public static async Task<Result> ImportLinks(IReadOnlyList<string> links, Action<string> progress = null)
    {
        string folder = newTempFolder();
        var files = new List<string>();
        var errors = new List<string>();
        var failed = new List<string>();

        try
        {
            for (int i = 0; i < links.Count; i++)
            {
                string link = links[i];
                string label = links.Count > 1 ? $"({i + 1}/{links.Count}) " : "";

                try
                {
                    Uri uri = checkedUri(new Uri(link));
                    string name = fileNameFromUri(uri);
                    string ext = name.GetExtension().ToLowerInvariant();

                    if (ext != "zip" && !MapParser.IsValidExt(ext))
                    {
                        throw new InvalidOperationException($"{name} is not a map or .zip map pack");
                    }

                    string target = uniquePath(folder, name);

                    report(progress, $"Downloading {label}{name}");
                    await download(uri, target, bytes => report(progress, $"Downloading {label}{name} ({formatSize(bytes)})"));

                    if (ext == "zip")
                    {
                        report(progress, $"Unpacking {label}{name}");
                        List<string> extracted = await Task.Run(() => extractMaps(target, folder));

                        if (extracted.Count == 0)
                        {
                            throw new InvalidOperationException($"{name} has no maps inside");
                        }

                        files.AddRange(extracted);
                    }
                    else
                    {
                        files.Add(target);
                    }
                }
                catch (Exception exception)
                {
                    errors.Add(describe(link, exception));
                    failed.Add(link);
                    Logger.Log($"Link import failed: {exception.Message}", true);
                }
            }

            if (files.Count > 0)
            {
                report(progress, I18n.TrN("Installing {0} map", "Installing {0} maps", files.Count, files.Count));
                await MapParser.BulkImport([.. files], notify: true);
            }
        }
        finally
        {
            deleteQuietly(folder);
        }

        return new Result(files.Count, errors, failed);
    }

    /// <summary>
    /// Imports picked or dropped files, unpacking any .zip map packs among them
    /// </summary>
    public static async Task ImportFiles(string[] paths, bool notify = false)
    {
        string[] zips = paths.Where(path => path.GetExtension().ToLowerInvariant() == "zip").ToArray();

        if (zips.Length == 0)
        {
            await MapParser.BulkImport(paths, notify);
            return;
        }

        string folder = newTempFolder();

        try
        {
            var files = paths.Except(zips).ToList();

            foreach (string zip in zips)
            {
                try
                {
                    List<string> extracted = await Task.Run(() => extractMaps(zip, folder));

                    if (extracted.Count == 0)
                    {
                        _ = ToastNotification.Notify($"{zip.GetFile()} has no maps inside", 1, autoTraslate: false);
                    }

                    files.AddRange(extracted);
                }
                catch (Exception exception)
                {
                    Logger.Log($"Could not unpack {zip}: {exception.Message}", true);
                    _ = ToastNotification.Notify($"Could not unpack {zip.GetFile()}", 2, autoTraslate: false);
                }
            }

            await MapParser.BulkImport([.. files], notify);
        }
        finally
        {
            deleteQuietly(folder);
        }
    }

    public static void CleanUpLeftovers() => deleteQuietly(tempRoot);

    #region Helpers

    private static HttpClient createHttpClient()
    {
        // Redirects are followed manually so every hop is checked against the host allowlist
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RhythiaPlus/1.0");

        return client;
    }

    /// <summary>
    /// Discord attachment hosts only (exact host match, no lookalike domains)
    /// </summary>
    private static bool isAllowedHost(Uri uri)
    {
        string host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();

        return uri.Scheme == Uri.UriSchemeHttps && (host == "cdn.discordapp.com" || host == "media.discordapp.net");
    }

    private static Uri checkedUri(Uri uri)
    {
        if (!isAllowedHost(uri))
        {
            throw new InvalidOperationException("Only Discord attachment links are supported");
        }

        return uri;
    }

    private static async Task download(Uri uri, string target, Action<long> onProgress)
    {
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            // Times out waiting for the response headers, then whenever the body stalls; a slow but steady download keeps going
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(connect_timeout_seconds));
            using HttpResponseMessage response = await http.GetAsync(checkedUri(uri), HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            int status = (int)response.StatusCode;

            if (status is >= 300 and < 400 && response.Headers.Location != null)
            {
                uri = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(uri, response.Headers.Location);
                continue;
            }

            if (status is 403 or 404)
            {
                throw new LinkExpiredException();
            }

            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength > max_download_bytes)
            {
                throw new InvalidOperationException("Download is too large");
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            await using FileStream file = File.Create(target);
            byte[] chunk = new byte[81920];
            long total = 0;
            ulong lastReport = 0;

            while (true)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(stall_timeout_seconds));

                int read = await stream.ReadAsync(chunk, timeout.Token);

                if (read == 0)
                {
                    break;
                }

                total += read;

                if (total > max_download_bytes)
                {
                    throw new InvalidOperationException("Download is too large");
                }

                await file.WriteAsync(chunk.AsMemory(0, read), timeout.Token);

                ulong now = Time.GetTicksMsec();

                if (now - lastReport > 150)
                {
                    lastReport = now;
                    onProgress?.Invoke(total);
                }
            }

            onProgress?.Invoke(total);
            return;
        }

        throw new InvalidOperationException("Too many redirects");
    }

    /// <summary>
    /// Copies the map files out of a zip into a flat folder. Only file names are kept, so entries can't escape the folder
    /// </summary>
    private static List<string> extractMaps(string zipPath, string folder)
    {
        var extracted = new List<string>();
        long total = 0;

        using ZipArchive archive = ZipFile.OpenRead(zipPath);

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string name = sanitize(Path.GetFileName(entry.FullName.Replace('\\', '/')));

            if (
                name.Length == 0
                || entry.FullName.StartsWith("__MACOSX", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("._", StringComparison.Ordinal)
                || !archive_map_exts.Contains(name.GetExtension().ToLowerInvariant())
            )
            {
                continue;
            }

            total += entry.Length;

            if (total > max_extracted_bytes)
            {
                throw new InvalidOperationException("Map pack is too large");
            }

            string target = uniquePath(folder, name);

            // ZipArchive refuses entries that inflate past their declared length, so Length is a real cap
            entry.ExtractToFile(target, false);
            extracted.Add(target);
        }

        return extracted;
    }

    private static string fileNameFromUri(Uri uri)
    {
        string name = sanitize(Uri.UnescapeDataString(uri.AbsolutePath.Split('/').LastOrDefault() ?? ""));

        if (name.Length == 0)
        {
            throw new InvalidOperationException("Link has no file name");
        }

        return name;
    }

    private static string sanitize(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        name = name.Trim().TrimStart('.');

        // Decoding goes by the lowercase extension
        string ext = Path.GetExtension(name);

        return name[..^ext.Length] + ext.ToLowerInvariant();
    }

    private static string uniquePath(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        string stem = Path.GetFileNameWithoutExtension(name);
        string ext = Path.GetExtension(name);

        for (int i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(folder, $"{stem} ({i}){ext}");
        }

        return path;
    }

    private static string newTempFolder()
    {
        string folder = Path.Combine(tempRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        return folder;
    }

    private static void deleteQuietly(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch (Exception exception)
        {
            Logger.Log($"Could not delete {folder}: {exception.Message}", true);
        }
    }

    private static string describe(string link, Exception exception)
    {
        string name = link;

        if (Uri.TryCreate(link, UriKind.Absolute, out Uri uri))
        {
            name = uri.AbsolutePath.Split('/').LastOrDefault() is { Length: > 0 } last ? Uri.UnescapeDataString(last) : uri.Host;
        }

        string reason = exception switch
        {
            LinkExpiredException => "link expired, copy it again from Discord",
            TaskCanceledException => "download timed out",
            HttpRequestException => "could not reach Discord",
            InvalidDataException => "not a valid .zip file",
            _ => exception.Message,
        };

        return $"{name}: {reason}";
    }

    private static string formatSize(long bytes) =>
        bytes >= 1 << 20 ? $"{bytes / (double)(1 << 20):0.0} MB" : $"{Math.Max(bytes / 1024, 1)} KB";

    private static void report(Action<string> progress, string text)
    {
        if (progress != null)
        {
            Callable.From(() => progress(text)).CallDeferred();
        }
    }

    private class LinkExpiredException : Exception;

    [GeneratedRegex(@"https?://[^\s<>""]+", RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    #endregion
}
