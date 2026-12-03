using Avalonia.Media.Imaging;
using SkiaSharp;

namespace ReelCabin.Desktop;

/// <summary>
/// Turns a picture the viewer picked into the PNG kept as a poster: checked to be a picture, and no wider than the
/// largest poster the app asks TMDB for, so a viewer of a shared library can fetch it.
/// </summary>
public static class PosterImport
{
    public const int MaxWidth = 780;

    // Far past any poster or photo; a file or a picture beyond this would take gigabytes to read.
    private const long MaxFileBytes = 50 * 1024 * 1024;
    private const long MaxPixels = 100_000_000;

    /// <exception cref="InvalidDataException">The file is no picture the app can read, or is far too large.</exception>
    public static byte[] ToPng(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > MaxFileBytes) throw new InvalidDataException("That file is too large for a poster.");

        using var bytes = new MemoryStream();
        file.CopyTo(bytes);
        return ToPng(bytes);
    }

    /// <summary>A picture already read (a pasted one), as <see cref="ToPng(string)"/> turns a file.</summary>
    /// <exception cref="InvalidDataException">The bytes are no picture the app can read, or far too many.</exception>
    public static byte[] ToPng(byte[] picture)
    {
        if (picture.LongLength > MaxFileBytes) throw new InvalidDataException("That picture is too large for a poster.");

        using var bytes = new MemoryStream(picture, 0, picture.Length, writable: false, publiclyVisible: true);
        return ToPng(bytes);
    }

    private static byte[] ToPng(MemoryStream bytes)
    {
        // The size is read from the header first, so a huge picture is never decoded whole.
        bytes.Position = 0;
        using var data = SKData.CreateCopy(bytes.GetBuffer().AsSpan(0, (int)bytes.Length));
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("That file isn't a picture.");
        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if (width <= 0 || height <= 0 || (long)width * height > MaxPixels)
            throw new InvalidDataException("That picture is too large for a poster.");

        try
        {
            using var picture = width > MaxWidth
                ? Bitmap.DecodeToWidth(bytes, MaxWidth, BitmapInterpolationMode.HighQuality)
                : new Bitmap(bytes);
            using var png = new MemoryStream();
            picture.Save(png, PngBitmapEncoderOptions.Default);
            return png.ToArray();
        }
        catch (Exception e)
        {
            // A file with a good header and bad contents: the decoder does not say which exception it throws.
            throw new InvalidDataException("That file isn't a picture.", e);
        }
    }
}
