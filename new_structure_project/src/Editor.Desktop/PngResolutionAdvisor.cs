using Editor.Application;
using Editor.Core;

namespace Editor.Desktop;

/// <summary>Width hints for one unchanging export snapshot, using the exporter's exact quality checks.</summary>
internal sealed class PngResolutionAdvisor(EditorDocument snapshot,
    Func<AssetBlob, (int Width, int Height)> readDimensions, bool transparent)
{
    private readonly Dictionary<AssetBlob, (int Width, int Height)> _sizes = new(ReferenceEqualityComparer.Instance);
    private bool _unknown;
    private bool _searched;
    private int? _suggested;

    public sealed record Advice(IReadOnlyList<ExportWarning> Warnings, bool Unknown, int? SuggestedWidth);

    public Advice Assess(int width)
    {
        var warnings = WarningsAt(width);
        if (warnings.Length == 0 || _unknown) return new(warnings, _unknown, null);
        if (!_searched)
        {
            // Every sample scales monotonically with width. The requested size is already
            // valid and has a warning, so the largest acceptable width must be below it.
            // At an ideal height of exactly 0.5 the exporter rounds to zero (ties to even).
            var first = snapshot.CanvasWidth / (2 * snapshot.CanvasHeight) + 1;
            var last = width - 1;
            while (first <= last)
            {
                var middle = first + (last - first) / 2;
                if (WarningsAt(middle).Length == 0)
                {
                    _suggested = middle;
                    first = middle + 1;
                }
                else last = middle - 1;
            }
            _searched = true;
        }
        return new(warnings, _unknown, _unknown ? null : _suggested);
    }

    private ExportWarning[] WarningsAt(int width) =>
        ExportPreflight.Inspect(snapshot, _ => false, width, Read, transparentBackground: transparent)
            .Where(warning => warning.Kind == ExportWarningKind.LowResolutionArtwork).ToArray();

    private (int Width, int Height) Read(AssetBlob image)
    {
        if (_sizes.TryGetValue(image, out var size)) return size;
        try { size = readDimensions(image); }
        catch (Exception error) when (error is not OutOfMemoryException) { size = default; }
        if (size.Width <= 0 || size.Height <= 0) _unknown = true;
        _sizes[image] = size;
        return size;
    }
}
