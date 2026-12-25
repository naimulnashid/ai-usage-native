using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SkiaSharp;
using Svg.Skia;
using Windows.Storage.Streams;

namespace UsageApp.Imaging;

/// <summary>
/// Turns an image file into something XAML can draw.
/// </summary>
/// <remarks>
/// SVG goes through Svg.Skia, rasterised at the size it will be shown times the
/// display scale (times two, for a little supersampling), rather than through
/// WinUI's SvgImageSource. That renderer supports a subset of SVG - no text, no
/// filters, no CSS in a &lt;style&gt; block - and a file it cannot handle
/// simply draws nothing, which is the one failure a logo folder must not have.
/// Rendering on a worker thread also keeps a folder of logos off the UI thread.
/// </remarks>
public static class ImageLoader
{
    /// <summary>
    /// Draws one SVG on a worker thread and drops it. Svg.Skia's first drawing
    /// in a process is slow, and the first page reads the logos' colours on the
    /// UI thread: without this the whole window waits for it there.
    /// </summary>
    public static void WarmUp() =>
        _ = Task.Run(() => Pixels(Path.Combine(AppContext.BaseDirectory, "Assets", "app-icon.svg"), 16));

    /// <summary>PNG bytes for an SVG, fitted and centred in a square.</summary>
    public static byte[]? RenderSvg(string path, int pixels)
    {
        try
        {
            using var svg = new SKSvg();
            var picture = svg.Load(path);
            if (picture is null) return null;
            var bounds = picture.CullRect;
            if (bounds.Width <= 0 || bounds.Height <= 0) return null;
            var scale = pixels / Math.Max(bounds.Width, bounds.Height);
            using var bitmap = new SKBitmap(pixels, pixels, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate((pixels - bounds.Width * scale) / 2, (pixels - bounds.Height * scale) / 2);
                canvas.Scale(scale);
                canvas.Translate(-bounds.Left, -bounds.Top);
                canvas.DrawPicture(picture);
            }
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// A logo's pixels as straight RGBA, fitted and centred in a square of
    /// <paramref name="pixels"/> - what the dominant-colour reading needs. SVG
    /// through Svg.Skia like everything else, raster files decoded by Skia.
    /// Null when the file cannot be read.
    /// </summary>
    public static byte[]? Pixels(string path, int pixels)
    {
        try
        {
            using var bitmap = new SKBitmap(new SKImageInfo(pixels, pixels, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    using var svg = new SKSvg();
                    var picture = svg.Load(path);
                    if (picture is null) return null;
                    var bounds = picture.CullRect;
                    if (bounds.Width <= 0 || bounds.Height <= 0) return null;
                    var scale = pixels / Math.Max(bounds.Width, bounds.Height);
                    canvas.Translate((pixels - bounds.Width * scale) / 2, (pixels - bounds.Height * scale) / 2);
                    canvas.Scale(scale);
                    canvas.Translate(-bounds.Left, -bounds.Top);
                    canvas.DrawPicture(picture);
                }
                else
                {
                    using var source = SKBitmap.Decode(path);
                    if (source is null || source.Width <= 0 || source.Height <= 0) return null;
                    var scale = (float)pixels / Math.Max(source.Width, source.Height);
                    var w = source.Width * scale;
                    var h = source.Height * scale;
                    using var paint = new SKPaint { IsAntialias = true };
                    using var image = SKImage.FromBitmap(source);
                    canvas.DrawImage(image, SKRect.Create((pixels - w) / 2, (pixels - h) / 2, w, h), new SKSamplingOptions(SKFilterMode.Linear), paint);
                }
            }
            return bitmap.Bytes;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Every image drawn so far, by file and drawn size, with the file's last
    /// write. A page is rebuilt on each refresh, tab and theme change, and drew
    /// every logo again. Touched on the UI thread only, like the images in it.
    /// </summary>
    private static readonly Dictionary<(string Path, int Pixels), (DateTime Written, ImageSource Image)> Drawn = [];

    /// <summary>
    /// An image source for any supported file, or null when it cannot be read.
    /// Call on the UI thread; the decoding work happens off it.
    /// </summary>
    public static async Task<ImageSource?> LoadAsync(string path, double displaySize, double scale)
    {
        try
        {
            var isSvg = path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);
            // A raster file is decoded as it is, whatever size it is shown at.
            var pixels = isSvg ? (int)Math.Ceiling(displaySize * Math.Max(1, scale) * 2) : 0;
            var written = File.GetLastWriteTimeUtc(path);
            if (Drawn.TryGetValue((path, pixels), out var drawn) && drawn.Written == written) return drawn.Image;

            byte[]? bytes;
            if (isSvg)
            {
                bytes = await Task.Run(() => RenderSvg(path, pixels));
            }
            else
            {
                bytes = await Task.Run(() => File.ReadAllBytes(path));
            }
            if (bytes is null || bytes.Length == 0) return null;

            var bitmap = new BitmapImage();
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            await bitmap.SetSourceAsync(stream);
            Drawn[(path, pixels)] = (written, bitmap);
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
