#:package Svg.Skia@5.2.3
#:property PublishAot=false
// Regenerates src/UsageApp/Assets/Marks/*.png, the sidebar's and title bar's
// marks, from the app icon and the vendors' SVGs.
//
//   dotnet run scripts/make-marks.cs
//
// Drawn ahead because Svg.Skia's first drawing in a process is slow enough to
// see: the marks drawn from SVG appeared after the one that was already a PNG.
// The PNGs are derived files and are committed, as app.ico is: change an SVG,
// then run this. The vendors' files themselves are never edited.
using SkiaSharp;
using Svg.Skia;

var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ScriptPath())!, ".."));
var assets = Path.Combine(root, "src", "UsageApp", "Assets");
var target = Path.Combine(assets, "Marks");
Directory.CreateDirectory(target);

// Twice the drawn size (AgentMark.For) at 200% display scale.
Write("app-icon.svg", "app-icon.png", 96);
Write(Path.Combine("AgentMarks", "claude-code.svg"), "claude-code.png", 96);
Write(Path.Combine("AgentMarks", "codex.svg"), "codex.png", 176);
// OpenAI's own black variant of its white mark, for the light theme.
Write(Path.Combine("AgentMarks", "codex.svg"), "codex-black.png", 176, black: true);

void Write(string source, string name, int size, bool black = false)
{
    using var svg = new SKSvg();
    var picture = svg.Load(Path.Combine(assets, source)) ?? throw new InvalidOperationException($"Could not read {source}");
    var bounds = picture.CullRect;
    var scale = size / Math.Max(bounds.Width, bounds.Height);
    using var bitmap = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
    using (var canvas = new SKCanvas(bitmap))
    {
        canvas.Clear(SKColors.Transparent);
        canvas.Translate((size - bounds.Width * scale) / 2, (size - bounds.Height * scale) / 2);
        canvas.Scale(scale);
        canvas.Translate(-bounds.Left, -bounds.Top);
        using var paint = new SKPaint();
        if (black) paint.ColorFilter = SKColorFilter.CreateBlendMode(SKColors.Black, SKBlendMode.SrcIn);
        canvas.DrawPicture(picture, paint);
    }
    using var image = SKImage.FromBitmap(bitmap);
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(Path.Combine(target, name), data.ToArray());
    Console.WriteLine($"Wrote {name} ({size} px, {data.Size:N0} bytes)");
}

static string ScriptPath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
