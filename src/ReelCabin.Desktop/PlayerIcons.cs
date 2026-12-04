using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using ReelCabin.Core.Players.MediaControls;

namespace ReelCabin.Desktop;

/// <summary>
/// A player's own icon: from the exe of an installed player, as Windows shows it for the program, or the logo a
/// Microsoft Store app (<c>shell:AppsFolder\…</c>) ships, which unlike the shell's picture of it has no plate behind
/// it. Either is made at the pixels it is drawn at on this screen, so nothing rescales it into a blur.
/// </summary>
public static partial class PlayerIcons
{
    /// <summary>The side of <c>Image.playerIcon</c>, in device-independent pixels.</summary>
    public const int DrawnSize = 20;

    private static readonly ConcurrentDictionary<(string Path, int Pixels, bool Light), Bitmap?> Cache = new();

    /// <summary>The icon of the program at <paramref name="path"/>, or null when Windows gives none.</summary>
    public static Bitmap? For(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !OperatingSystem.IsWindows()) return null;

        var app = Application.Current;
        var scaling = (app?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.RenderScaling ?? 1;
        return Cache.GetOrAdd(
            (path.ToUpperInvariant(), PixelsAt(scaling), app?.ActualThemeVariant == ThemeVariant.Light),
            key => Load(path, key.Pixels, key.Light));
    }

    /// <summary>How many screen pixels the icon covers at a display scaling (1.5 for 150%).</summary>
    public static int PixelsAt(double scaling) => Math.Max(DrawnSize, (int)Math.Ceiling((DrawnSize * scaling) - 0.01));

    /// <summary>A program path to its icon, for bindings.</summary>
    public static readonly IValueConverter FromPath = new FuncValueConverter<string?, Bitmap?>(For);

    /// <summary><see cref="FromPath"/>, with the image in the parameter for a program that gives no icon or is not on this PC.</summary>
    public static readonly IValueConverter FromPathOr = new FuncValueConverter<string?, IImage?, IImage?>((path, fallback) => For(path) ?? fallback);

    private static Bitmap? Load(string path, int pixels, bool lightTheme) =>
        StoreApp.AppIdOf(path) is { } appId
            ? StoreLogo(appId, pixels, lightTheme) ?? ShellImage(path, pixels)
            : ShellImage(path, pixels);

    private static Bitmap? StoreLogo(string appId, int pixels, bool lightTheme)
    {
        if (StoreAppLogo.PathFor(appId, pixels, lightTheme) is not { } file) return null;

        try
        {
            using var stream = File.OpenRead(file);
            var logo = new Bitmap(stream);
            if (logo.PixelSize.Width == pixels && logo.PixelSize.Height == pixels) return logo;

            using (logo) return logo.CreateScaledBitmap(new PixelSize(pixels, pixels), BitmapInterpolationMode.HighQuality);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static Bitmap? ShellImage(string path, int pixels)
    {
        nint item = 0, bitmap = 0;
        try
        {
            var factoryId = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, 0, factoryId, out item) != 0 || item == 0) return null;

            var factory = (IShellItemImageFactory)Marshal.GetObjectForIUnknown(item);
            if (factory.GetImage(new NativeSize(pixels, pixels), IconOnly, out bitmap) != 0 || bitmap == 0) return null;

            return ToBitmap(bitmap);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException)
        {
            return null;
        }
        finally
        {
            if (bitmap != 0) _ = DeleteObject(bitmap);
            if (item != 0) Marshal.Release(item);
        }
    }

    // The shell's icon bitmap is 32-bit BGRA with premultiplied alpha. Read top-down into a buffer Avalonia takes as is.
    private static Bitmap? ToBitmap(nint hbitmap)
    {
        if (GetObject(hbitmap, Marshal.SizeOf<NativeBitmap>(), out var info) == 0 || info.Width <= 0 || info.Height == 0) return null;

        var width = info.Width;
        var height = Math.Abs(info.Height);
        var header = new BitmapInfoHeader
        {
            Size = Marshal.SizeOf<BitmapInfoHeader>(),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
        };
        var pixels = new byte[width * height * 4];
        var dc = GetDC(0);
        try
        {
            if (GetDIBits(dc, hbitmap, 0, (uint)height, pixels, ref header, 0) == 0) return null;
        }
        finally
        {
            _ = ReleaseDC(0, dc);
        }

        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, handle.AddrOfPinnedObject(),
                new PixelSize(width, height), new Vector(96, 96), width * 4);
        }
        finally
        {
            handle.Free();
        }
    }

    private const int IconOnly = 0x4;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeSize(int Cx, int Cy);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out nint bitmap);
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, nint bindContext, in Guid interfaceId, out nint item);

    [LibraryImport("gdi32.dll")]
    private static partial int GetObjectW(nint handle, int size, out NativeBitmap bitmap);

    private static int GetObject(nint handle, int size, out NativeBitmap bitmap) => GetObjectW(handle, size, out bitmap);

    [LibraryImport("gdi32.dll")]
    private static partial int GetDIBits(nint dc, nint bitmap, uint start, uint lines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint handle);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);
}
