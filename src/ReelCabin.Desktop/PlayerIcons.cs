using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ReelCabin.Desktop;

/// <summary>
/// A player's own icon, as Windows shows it for the program: from the exe of an installed player, or from the Start menu
/// entry of a Microsoft Store app (<c>shell:AppsFolder\…</c>).
/// </summary>
public static partial class PlayerIcons
{
    // Drawn at 20 px; 32 keeps it sharp at 150% scaling.
    private const int Size = 32;

    private static readonly ConcurrentDictionary<string, Bitmap?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The icon of the program at <paramref name="path"/>, or null when Windows gives none.</summary>
    public static Bitmap? For(string? path) =>
        string.IsNullOrWhiteSpace(path) || !OperatingSystem.IsWindows() ? null : Cache.GetOrAdd(path, Load);

    /// <summary>A program path to its icon, for bindings.</summary>
    public static readonly IValueConverter FromPath = new FuncValueConverter<string?, Bitmap?>(For);

    private static Bitmap? Load(string path)
    {
        nint item = 0, bitmap = 0;
        try
        {
            var factoryId = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, 0, factoryId, out item) != 0 || item == 0) return null;

            var factory = (IShellItemImageFactory)Marshal.GetObjectForIUnknown(item);
            if (factory.GetImage(new NativeSize(Size, Size), IconOnly | BiggerSizeOk, out bitmap) != 0 || bitmap == 0) return null;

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
    private const int BiggerSizeOk = 0x1;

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
