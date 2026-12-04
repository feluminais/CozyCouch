using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>What happens after a "Delete from disk" was confirmed, for the title page and a card's menu.</summary>
internal static class DiskDelete
{
    public const string NothingToDelete = "No files on disk to delete.";

    /// <summary>Sends the previewed files to the Recycle Bin and logs what happened.</summary>
    /// <returns>What to tell the viewer: a line for what went, a line for each file that stayed, and whether any did.</returns>
    public static async Task<(IReadOnlyList<string> Lines, bool AnyKept)> RunAsync(IOwnerLibrary library, ActivityHub hub, DeletePreview preview)
    {
        DeleteResult result;
        try
        {
            result = await library.DeleteFromDiskAsync(preview);
        }
        catch (Exception e)
        {
            hub.Log(ActivityLevel.Error, $"Couldn't delete the files: {e.Message}");
            return ([$"Couldn't delete the files: {e.Message}"], true);
        }

        var lines = new List<string>();
        if (result.Deleted.Count > 0)
        {
            lines.Add($"Deleted {Plural.Of(result.Deleted.Count, "file")}.");
            hub.Log(ActivityLevel.Info, $"Deleted {Plural.Of(result.Deleted.Count, "file")} of {preview.TitleName}.");
        }

        foreach (var failure in result.Failed)
        {
            var line = $"Kept {Path.GetFileName(failure.Path)}: {failure.Reason}";
            lines.Add(line);
            hub.Log(ActivityLevel.Warning, line);
        }

        return (lines, result.Failed.Count > 0);
    }
}
