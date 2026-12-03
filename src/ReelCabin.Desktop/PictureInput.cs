using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using SkiaSharp;

namespace ReelCabin.Desktop;

/// <summary>
/// A picture pasted or dropped on the poster picker, read for the photo editor (<see cref="PosterImport"/>): a copied
/// or dragged picture file from this PC, or picture data copied from a browser or a screenshot tool.
/// </summary>
public static class PictureInput
{
    /// <summary>The drag carries a file or a picture, so it may be dropped.</summary>
    public static bool MayHold(IDataTransfer data) => data.Contains(DataFormat.File) || data.Contains(DataFormat.Bitmap);

    /// <summary>The picture on the clipboard, or null when it holds none.</summary>
    /// <exception cref="InvalidDataException">What it holds is no picture, or is far too large.</exception>
    public static async Task<SKBitmap?> FromClipboardAsync(IClipboard clipboard)
    {
        // A file copied in Explorer comes first: its own bytes beat the thumbnail some programs put beside it.
        if (await clipboard.TryGetFileAsync() is { } file) return await FromFileAsync(file);

        using var bitmap = await clipboard.TryGetBitmapAsync();
        return bitmap is null ? null : await FromBitmapAsync(bitmap);
    }

    /// <summary>The picture dropped, or null when the drop held none.</summary>
    /// <exception cref="InvalidDataException">What was dropped is no picture, or is far too large.</exception>
    public static async Task<SKBitmap?> FromDropAsync(IDataTransfer data)
    {
        if (data.TryGetFile() is { } file) return await FromFileAsync(file);

        using var bitmap = data.TryGetBitmap();
        return bitmap is null ? null : await FromBitmapAsync(bitmap);
    }

    private static Task<SKBitmap> FromFileAsync(IStorageItem item)
    {
        if (item is not IStorageFile) throw new InvalidDataException("That's a folder. Use a picture file.");
        if (item.TryGetLocalPath() is not { } path) throw new InvalidDataException("Use a picture saved on this PC.");

        return Task.Run(() => PosterImport.Load(path));
    }

    private static async Task<SKBitmap> FromBitmapAsync(Bitmap bitmap)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, PngBitmapEncoderOptions.Default);
        var bytes = png.ToArray();
        return await Task.Run(() => PosterImport.Load(bytes));
    }
}
