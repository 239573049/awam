using System;
using System.IO;
using AwAUI.Graphics;
using AwAUI.Imaging;
using AwAUI.UI;

namespace Awam.App;

/// <summary>Embedded application icon (from the provided green pulse PNG), used for the window, title bar and About page.</summary>
public static class AppIcon
{
    const string ResourceName = "Awam.App.Assets.awam-icon.png";
    static readonly Lazy<byte[]> s_png = new(LoadPng, isThreadSafe: true);
    static readonly Lazy<ImageSource> s_source = new(() => ImageSource.FromBytes(s_png.Value, "awam-app-icon"), isThreadSafe: true);
    static readonly Lazy<Bitmap> s_bitmap = new(() => PngCodec.Decode(s_png.Value), isThreadSafe: true);

    public static byte[] PngBytes => s_png.Value;
    public static ImageSource Source => s_source.Value;
    public static Bitmap WindowBitmap => s_bitmap.Value;

    static byte[] LoadPng()
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("Embedded app icon resource is missing: " + ResourceName);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
