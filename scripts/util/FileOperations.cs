using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

public class FileOperations
{
    /// <summary>
    /// Writes a file so that a crash leaves either the old or the new contents, never half of them
    /// </summary>
    public static void WriteSafely(string path, string contents) => WriteSafely(path, new UTF8Encoding(false).GetBytes(contents));

    /// <inheritdoc cref="WriteSafely(string, string)"/>
    public static void WriteSafely(string path, byte[] contents)
    {
        string temporary = $"{path}.tmp";

        using (FileStream stream = File.Create(temporary))
        {
            stream.Write(contents);
            stream.Flush(true);
        }

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, path, true);
                return;
            }
            catch (Exception exception) when (attempt < 4 && exception is IOException or UnauthorizedAccessException)
            {
                // A virus scanner or backup tool can hold the file for a moment
                Thread.Sleep(25 * attempt);
            }
        }
    }

    public static void CopyDir(string source, string destination, bool overwrite = false)
    {
        if (!Directory.Exists(source))
        {
            Logger.Error($"Path {source} does not exist.");
            return;
        }

        string fullSource = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        string fullDestination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));

        if (string.Equals(fullSource, fullDestination, pathComparison))
        {
            Logger.Error($"Can not copy {source} into itself.");
            return;
        }

        copyDir(fullSource, fullDestination, overwrite, fullDestination);
    }

    private static StringComparison pathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static void copyDir(string source, string destination, bool overwrite, string root)
    {
        // List the source before creating the destination, which may be inside it
        string[] files = Directory.GetFiles(source);
        string[] dirs = Directory.GetDirectories(source);

        Directory.CreateDirectory(destination);

        foreach (string file in files)
        {
            string fileName = Path.GetFileName(file);
            string destinationFile = Path.Combine(destination, fileName);
            File.Copy(file, destinationFile, overwrite);
        }

        foreach (string dir in dirs)
        {
            // Copying into a subfolder of the source: skip the destination or it would copy itself forever
            if (string.Equals(dir, root, pathComparison))
            {
                continue;
            }

            string dirName = Path.GetFileName(dir);
            string destinationDir = Path.Combine(destination, dirName);
            copyDir(dir, destinationDir, overwrite, root);
        }
    }
}
