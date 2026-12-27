namespace Editor.Core;

/// <summary>Grid guides use logical canvas units. Page edges are already snap targets.</summary>
public sealed record GuideGrid(double CellWidth, double CellHeight, IReadOnlyList<ManualGuide> Guides)
{
    public const int MaxDivisions = 32;

    public static GuideGrid Create(int width, int height, int columns, int rows, double inset, double gap)
    {
        if (columns is < 1 or > MaxDivisions || rows is < 1 or > MaxDivisions)
            throw new InvalidDataException($"列数和行数应为 1 到 {MaxDivisions} 的整数。");
        if (!double.IsFinite(inset) || !double.IsFinite(gap) || inset < 0 || gap < 0)
            throw new InvalidDataException("边距和间距应为非负数。");

        var guides = new List<ManualGuide>();
        var cellWidth = AddAxis(width, columns, true);
        var cellHeight = AddAxis(height, rows, false);
        if (guides.Count == 0)
            throw new InvalidDataException("网格内没有分隔线，请增加行列数或边距。");
        return new(cellWidth, cellHeight, guides.AsReadOnly());

        double AddAxis(int length, int divisions, bool vertical)
        {
            var cell = (length - 2 * inset - gap * (divisions - 1)) / divisions;
            if (cell < 1)
                throw new InvalidDataException("每格宽高至少为 1 像素，请减小边距、间距或行列数。");
            if (inset > 0) guides.Add(new(vertical, inset));
            for (var i = 1; i < divisions; i++)
            {
                var start = inset + i * (cell + gap);
                if (gap > 0) guides.Add(new(vertical, start - gap));
                guides.Add(new(vertical, start));
            }
            if (inset > 0) guides.Add(new(vertical, length - inset));
            return cell;
        }
    }
}
