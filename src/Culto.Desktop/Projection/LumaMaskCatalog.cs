using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Culto.Desktop.Projection;

public sealed record LumaMaskInfo(string Id, string Name, string Category);

internal sealed record LumaMaskData(int Width, int Height, byte[] Luma, BitmapSource Thumbnail);

public static class LumaMaskCatalog
{
    public static readonly IReadOnlyList<LumaMaskInfo> Bundled =
    [
        // Orgánicos
        new("watercolor.png", "Acuarela", "Orgánicos"),
        new("cloud.png", "Nubes", "Orgánicos"),
        new("fractal.png", "Fractal", "Orgánicos"),
        new("burst.png", "Destello", "Orgánicos"),
        new("sinus9.png", "Ondas", "Orgánicos"),

        // Cortinas y puertas
        new("curtain.png", "Cortina", "Cortinas"),
        new("barndoor-h.png", "Puerta horizontal", "Cortinas"),
        new("barndoor-v.png", "Puerta vertical", "Cortinas"),
        new("barndoor-topleft.png", "Puerta diagonal ↘", "Cortinas"),
        new("barndoor-botleft.png", "Puerta diagonal ↗", "Cortinas"),
        new("blinds-h.png", "Persianas", "Cortinas"),
        new("strips-h.png", "Franjas horizontales", "Cortinas"),
        new("strips-v.png", "Franjas verticales", "Cortinas"),
        new("stripes.png", "Rayas", "Cortinas"),

        // Radiales y dinámicos
        new("iris.png", "Iris circular", "Radiales"),
        new("clock.png", "Reloj", "Radiales"),
        new("spiral.png", "Espiral", "Radiales"),
        new("fan.png", "Abanico", "Radiales"),
        new("circles.png", "Círculos", "Radiales"),

        // Geométricos
        new("linear-h.png", "Lineal horizontal", "Geométricos"),
        new("linear-v.png", "Lineal vertical", "Geométricos"),
        new("linear-topleft.png", "Diagonal ↘", "Geométricos"),
        new("linear-topright.png", "Diagonal ↙", "Geométricos"),
        new("square.png", "Cuadro central", "Geométricos"),
        new("squares.png", "Cuadrícula", "Geométricos"),
        new("checkerboard-small.png", "Tablero", "Geométricos"),
        new("box-topleft.png", "Esquina sup. izq.", "Geométricos"),
        new("box-topright.png", "Esquina sup. der.", "Geométricos"),
        new("box-botleft.png", "Esquina inf. izq.", "Geométricos"),
        new("box-botright.png", "Esquina inf. der.", "Geométricos"),
        new("zigzag-h.png", "Zigzag horizontal", "Geométricos"),
        new("zigzag-v.png", "Zigzag vertical", "Geométricos"),
        new("parallel-zigzag-h.png", "Doble zigzag H", "Geométricos"),
        new("parallel-zigzag-v.png", "Doble zigzag V", "Geométricos")
    ];

    private static readonly ConcurrentDictionary<string, LumaMaskData> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static string? _resolvedDirectory;

    public static string? ResolveWipesDirectory()
    {
        if (_resolvedDirectory is not null && Directory.Exists(_resolvedDirectory)) return _resolvedDirectory;
        var relative = Path.Combine("Runtime", "ObsMove", "data", "obs-plugins", "obs-transitions", "luma_wipes");
        for (var current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent)
        {
            var candidate = Path.Combine(current.FullName, relative);
            if (Directory.Exists(candidate))
            {
                _resolvedDirectory = candidate;
                return candidate;
            }
            var desktopBin = Path.Combine(current.FullName, "src", "Culto.Desktop", "bin", "Release", "net10.0-windows", relative);
            if (Directory.Exists(desktopBin))
            {
                _resolvedDirectory = desktopBin;
                return desktopBin;
            }
        }
        return null;
    }

    public static string? ResolveMaskPath(string maskId, string? customMaskPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customMaskPath) && File.Exists(customMaskPath))
            return customMaskPath;
        var dir = ResolveWipesDirectory();
        if (dir is null) return null;
        var safeName = Path.GetFileName(maskId);
        var path = Path.Combine(dir, safeName);
        return File.Exists(path) ? path : null;
    }

    public static BitmapSource GetThumbnail(string maskId, string? customMaskPath = null) =>
        GetMaskData(maskId, customMaskPath).Thumbnail;

    internal static LumaMaskData GetMaskData(string maskId, string? customMaskPath = null)
    {
        var path = ResolveMaskPath(maskId, customMaskPath);
        if (path is not null)
        {
            var stamp = File.GetLastWriteTimeUtc(path).Ticks;
            var key = $"{path}|{stamp}";
            return Cache.GetOrAdd(key, _ => LoadFromFile(path) ?? CreateProceduralFallback(maskId));
        }
        return Cache.GetOrAdd("fallback:" + maskId, _ => CreateProceduralFallback(maskId));
    }

    private static LumaMaskData? LoadFromFile(string path)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            // Cap working mask at 360x202 for sub-0.1ms per-frame opacity mask updates;
            // WPF hardware bilinear filtering keeps edges silky at any projector resolution.
            const int maxW = 360, maxH = 202;
            double scale = Math.Min(1.0, Math.Min((double)maxW / frame.PixelWidth, (double)maxH / frame.PixelHeight));
            BitmapSource working = scale < 0.999
                ? new TransformedBitmap(frame, new ScaleTransform(scale, scale))
                : frame;
            var gray = new FormatConvertedBitmap(working, PixelFormats.Gray8, null, 0);
            int w = gray.PixelWidth, h = gray.PixelHeight;
            var pixels = new byte[w * h];
            gray.CopyPixels(pixels, w, 0);

            double thumbScale = Math.Min(72.0 / frame.PixelWidth, 42.0 / frame.PixelHeight);
            var scaledThumb = new TransformedBitmap(frame, new ScaleTransform(thumbScale, thumbScale));
            var thumbBgra = new FormatConvertedBitmap(scaledThumb, PixelFormats.Bgra32, null, 0);
            int tw = Math.Max(1, thumbBgra.PixelWidth), th = Math.Max(1, thumbBgra.PixelHeight);
            var thumbPixels = new byte[tw * th * 4];
            thumbBgra.CopyPixels(thumbPixels, tw * 4, 0);
            BitmapSource thumb = BitmapSource.Create(tw, th, 96, 96, PixelFormats.Bgra32, null, thumbPixels, tw * 4);
            thumb.Freeze();
            return new LumaMaskData(w, h, pixels, thumb);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static LumaMaskData CreateProceduralFallback(string maskId)
    {
        const int w = 240, h = 135;
        var luma = new byte[w * h];
        var radial = maskId.Contains("iris", StringComparison.OrdinalIgnoreCase)
            || maskId.Contains("burst", StringComparison.OrdinalIgnoreCase)
            || maskId.Contains("circle", StringComparison.OrdinalIgnoreCase);
        var vertical = maskId.Contains("-v", StringComparison.OrdinalIgnoreCase);
        for (int y = 0; y < h; y++)
        {
            double ny = (y + 0.5) / h;
            for (int x = 0; x < w; x++)
            {
                double nx = (x + 0.5) / w;
                double v = radial
                    ? Math.Clamp(Math.Sqrt(Math.Pow((nx - 0.5) * 2, 2) + Math.Pow((ny - 0.5) * 2, 2)) / 1.42, 0, 1)
                    : vertical ? ny : nx;
                luma[y * w + x] = (byte)Math.Round(v * 255);
            }
        }
        var thumb = BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, luma, w);
        thumb.Freeze();
        return new LumaMaskData(w, h, luma, thumb);
    }
}
