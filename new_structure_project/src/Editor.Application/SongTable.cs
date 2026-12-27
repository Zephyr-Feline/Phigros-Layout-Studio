using System.Globalization;
using System.Text;

namespace Editor.Application;

/// <summary>Parses pasted values only. No file access, formulas, inferred roles or document edits.</summary>
public static class SongTable
{
    // Forty complete five-role groups fit in the 200-layer model. Allow escaping all text.
    public const int MaxInputLength = 1_000_000;
    private const int MaxTextLength = 4000;
    private const int FieldCount = 5;

    public static IReadOnlyList<SongInfoValues> Parse(string input, int expectedRows)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (expectedRows is < 1 or > 200) throw new ArgumentOutOfRangeException(nameof(expectedRows));
        if (input.Length > MaxInputLength)
            throw new InvalidDataException("表格过长，请只粘贴所选歌曲的五列数据。");
        if (input.Any(c => char.IsControl(c) && c is not ('\t' or '\r' or '\n')))
            throw new InvalidDataException("表格包含不支持的控制字符。");
        var text = input.TrimStart('\uFEFF').ReplaceLineEndings("\n");
        var separator = Separator(text);
        var result = new List<SongInfoValues>(expectedRows);
        var offset = 0;
        var line = 0;
        while (offset < text.Length)
        {
            line++;
            var fields = ReadRow(text, separator, ref offset, line);
            if (line == 1 && IsHeader(fields)) continue;
            if (result.Count == expectedRows)
                throw new InvalidDataException($"表格行数过多，只需要 {expectedRows} 首歌曲。");
            if (string.IsNullOrWhiteSpace(fields[0]))
                throw new InvalidDataException($"第 {line} 行缺少曲名。");
            var difficulty = fields[3].Trim().ToUpperInvariant();
            if (difficulty is not ("EZ" or "HD" or "IN" or "AT"))
                throw new InvalidDataException($"第 {line} 行的难度应为 EZ、HD、IN 或 AT。");
            if (!int.TryParse(fields[4].Trim(), NumberStyles.None, CultureInfo.InvariantCulture,
                out var level) || level < 1)
                throw new InvalidDataException($"第 {line} 行的等级必须是正整数。");
            result.Add(new(fields[0], fields[1], fields[2], difficulty, level));
        }
        if (result.Count != expectedRows)
            throw new InvalidDataException($"需要 {expectedRows} 行歌曲数据，当前只有 {result.Count} 行。");
        return result.AsReadOnly();
    }

    /// <summary>Reorder complete rows only when the two sets of titles match one-to-one.</summary>
    public static IReadOnlyList<SongInfoValues> MatchByTitle(IReadOnlyList<SongInfoValues> songs,
        IReadOnlyList<string> currentTitles)
    {
        ArgumentNullException.ThrowIfNull(songs);
        ArgumentNullException.ThrowIfNull(currentTitles);
        if (songs.Count != currentTitles.Count)
            throw new InvalidDataException("歌曲行数必须与工作台的组数相同。");

        // Clipboard text and the workbench can use different newline conventions.
        // Preserve spelling, punctuation, case and the literal title already in the document.
        static string Key(string title) => title.Trim().ReplaceLineEndings("\n");
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < currentTitles.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(currentTitles[i]))
                throw new InvalidDataException($"工作台第 {i + 1} 组是空曲名，请先补全或取消按曲名匹配。");
            var key = Key(currentTitles[i]);
            if (!positions.TryAdd(key, i))
                throw new InvalidDataException($"工作台第 {i + 1} 组与第 {positions[key] + 1} 组曲名重复，无法唯一匹配。");
        }
        var matched = new SongInfoValues[currentTitles.Count];
        for (var i = 0; i < songs.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(songs[i]?.Title))
                throw new InvalidDataException($"表格第 {i + 1} 首是空曲名，无法匹配。");
            if (!positions.TryGetValue(Key(songs[i].Title), out var position))
                throw new InvalidDataException($"在工作台找不到表格第 {i + 1} 首的曲名，请核对大小写或取消按曲名匹配。");
            if (matched[position] is not null)
                throw new InvalidDataException($"表格第 {i + 1} 首的曲名重复，无法唯一匹配。");
            matched[position] = songs[i] with { Title = currentTitles[position] };
        }
        return Array.AsReadOnly(matched);
    }

    private static bool IsHeader(string[] fields) =>
        fields.SequenceEqual(["曲名", "曲师", "谱师", "难度", "等级"]) ||
        fields.SequenceEqual(["Title", "Artist", "Charter", "Difficulty", "Level"], StringComparer.OrdinalIgnoreCase);

    // A spreadsheet cell may contain commas. Only consider tabs outside quotes in the first row.
    private static char Separator(string text)
    {
        var quoted = false;
        var cellStart = true;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"' && (quoted || cellStart))
            {
                if (quoted && i + 1 < text.Length && text[i + 1] == '"') { i++; continue; }
                quoted = !quoted;
            }
            if (!quoted && c == '\t') return '\t';
            if (!quoted && c == '\n') break;
            cellStart = !quoted && c == ',';
        }
        return ',';
    }

    private static string[] ReadRow(string text, char separator, ref int offset, int line)
    {
        var fields = new string[FieldCount];
        var value = new StringBuilder();
        for (var column = 0; column < FieldCount; column++)
        {
            value.Clear();
            var quoted = offset < text.Length && text[offset] == '"';
            if (quoted) offset++;
            while (offset < text.Length)
            {
                var c = text[offset];
                if (!quoted && (c == separator || c == '\n')) break;
                offset++;
                if (quoted && c == '"')
                {
                    if (offset < text.Length && text[offset] == '"') offset++;
                    else
                    {
                        quoted = false;
                        if (offset < text.Length && text[offset] != separator && text[offset] != '\n')
                            throw new InvalidDataException($"第 {line} 行的引号后应为分隔符或换行。");
                        break;
                    }
                }
                value.Append(c);
                if (value.Length > MaxTextLength)
                    throw new InvalidDataException($"第 {line} 行第 {column + 1} 列超过 {MaxTextLength} 个字符。");
            }
            if (quoted) throw new InvalidDataException($"第 {line} 行的引号没有闭合。");
            fields[column] = value.ToString();
            var endOfRow = offset == text.Length || text[offset] == '\n';
            if (endOfRow != (column == FieldCount - 1))
                throw new InvalidDataException($"第 {line} 行应为 5 列，按曲名、曲师、谱师、难度、等级排列。");
            if (offset < text.Length) offset++;
        }
        return fields;
    }
}
