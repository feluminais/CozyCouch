namespace ReelCabin.Core.Storage;

/// <summary>Tells a file that is gone from one that only can't be reached right now.</summary>
internal static class FilePresence
{
    /// <summary>
    /// True when the library folder is there and the file below it is not. False when the folder itself can't be
    /// found (a drive that is not connected), when the file is there, and when nothing can be said (access denied).
    /// </summary>
    public static bool IsGone(string folderPath, string relPath)
    {
        try
        {
            if (!Directory.Exists(folderPath)) return false;

            File.GetAttributes(Path.Combine(folderPath, relPath));
            return false;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // Asked again: the folder may have gone between the two looks.
            return Directory.Exists(folderPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
