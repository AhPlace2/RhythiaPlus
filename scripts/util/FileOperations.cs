using System;
using System.Collections.Generic;
using System.IO;

public class FileOperations
{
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
