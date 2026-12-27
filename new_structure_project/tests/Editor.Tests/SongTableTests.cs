using Editor.Application;
using Editor.Core;
using Editor.Desktop;
using NUnit.Framework;

namespace Editor.Tests;

public sealed class SongTableTests
{
    [Test]
    public void MatchingReordersWholeRecordsAndKeepsExistingTitleSpelling()
    {
        var input = SongTable.Parse("B,女,甲,AT,16\n\"A,\nC\",男,乙,HD,7\nb,,丙,EZ,4", 3);
        var ordered = SongTable.MatchByTitle(input, [" A,\r\nC ", "b", "B"]);
        Assert.That(ordered, Is.EqualTo(new[]
        {
            new SongInfoValues(" A,\r\nC ", "男", "乙", "HD", 7),
            new SongInfoValues("b", "", "丙", "EZ", 4),
            new SongInfoValues("B", "女", "甲", "AT", 16)
        }));
        Assert.That(input.Select(row => row.Title), Is.EqualTo(new[] { "B", "A,\nC", "b" }));
    }

    [TestCase(" A ", "A", "A", "B", "表格第 2")]
    [TestCase("A", "B", "A", " A ", "工作台第 2")]
    [TestCase("A", "B", "A", "b", "找不到")]
    [TestCase("A", "B", " ", "B", "空曲名")]
    public void MatchingNeverGuessesFromDuplicateMissingOrBlankTitles(string first, string second,
        string left, string right, string error)
    {
        var input = SongTable.Parse($"{first},,,IN,14\n{second},,,HD,9", 2);
        Assert.That(() => SongTable.MatchByTitle(input, [left, right]),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains(error));
        Assert.That(() => SongTable.MatchByTitle(input, [left]), Throws.TypeOf<InvalidDataException>());
    }

    [TestCase("曲名\t曲师\t谱师\t难度\t等级\r\n日,光\tA\tB\thd\t09\r\n")]
    [TestCase("\uFEFFTitle,Artist,Charter,Difficulty,Level\n\"日,光\",A,B,HD,9")]
    [TestCase("日,光\tA\tB\t HD \t9\n")]
    public void SheetAndCsvSupportOptionalHeadersAndLiteralCommas(string input) =>
        Assert.That(SongTable.Parse(input, 1), Is.EqualTo(new[] { new SongInfoValues("日,光", "A", "B", "HD", 9) }));

    [Test]
    public void LiteralInchMarksInAnUnquotedTitleCannotHideTheTabDelimiter()
    {
        Assert.That(SongTable.Parse("12\" mix, vol 2\tAria\tY\tIN\t13", 1).Single().Title,
            Is.EqualTo("12\" mix, vol 2"));
    }

    [Test]
    public void QuotedCellsEscapedQuotesLineBreaksAndEmptyCreditsStayLiteral()
    {
        var data = SongTable.Parse("\"A \"\"duo\"\"\",\"B\r\nC\",,in,16\r\nD,,=E,AT,1", 2);
        Assert.That(data[0], Is.EqualTo(new SongInfoValues("A \"duo\"", "B\nC", "", "IN", 16)));
        Assert.That(data[1], Is.EqualTo(new SongInfoValues("D", "", "=E", "AT", 1)));
        Assert.That(SongTable.Parse("\"A\tB\"\tX\t\tEZ\t2", 1).Single().Title, Is.EqualTo("A\tB"));
    }

    [TestCase("A,B,C,IN,10\nD,E,F,XX,9", 2, "第 2 行")]
    [TestCase("A,B,C,IN,10\n\nD,E,F,HD,9", 2, "第 2 行")]
    [TestCase("A,B,C,IN,10", 2, "2")]
    [TestCase("A,B,C,IN,10\nD,E,F,HD,9", 1, "1")]
    [TestCase("A,B,C,IN", 1, "5 列")]
    [TestCase("A,B,C,IN,10,extra", 1, "5 列")]
    [TestCase("A,B,C,AT,-1", 1, "正整数")]
    [TestCase("A,B,C,AT,0", 1, "正整数")]
    [TestCase("A,B,C,AT,15.2", 1, "正整数")]
    [TestCase("A,B,C,AT,2147483648", 1, "正整数")]
    [TestCase(",B,C,AT,15", 1, "曲名")]
    [TestCase("\"A,B,C,IN,10", 1, "引号")]
    [TestCase("\"A\"B,C,D,IN,10", 1, "引号")]
    [TestCase("A,B,C,\0,10", 1, "字符")]
    public void InvalidSheetReportsActionableError(string input, int count, string issue) =>
        Assert.That(() => SongTable.Parse(input, count), Throws.TypeOf<InvalidDataException>()
            .With.Message.Contains(issue));

    [Test]
    public void OversizedTablesAndFieldsAreRejectedInsteadOfTruncated()
    {
        Assert.That(() => SongTable.Parse(new string('x', SongTable.MaxInputLength + 1), 1),
            Throws.TypeOf<InvalidDataException>());
        Assert.That(() => SongTable.Parse(new string('x', 4001) + ",A,B,IN,10", 1),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains("4000"));
        Assert.That(SongTable.Parse(new string('x', 4000) + ",A,B,IN,10", 1).Single().Title.Length,
            Is.EqualTo(4000));
    }

    [Test]
    public void OneGroupCannotBeOverwrittenTwiceByADuplicateInputRow()
    {
        AvaloniaTestHost.EnsureStarted();
        var doc = StudioWorkspaceTests.Songs();
        var edit = new EditSession(doc);
        var request = Row(doc);
        Assert.That(() => edit.ApplySongInfoBatch([request, request], null, _ => { }),
            Throws.InvalidOperationException);
        Assert.That(edit.Document.StateEquals(doc), Is.True);
        Assert.That(edit.UndoCount, Is.Zero);
    }

    [Test]
    public void MetadataOnlyConfirmationDoesNotCleanUnrelatedAssetsOrEraseRedo()
    {
        AvaloniaTestHost.EnsureStarted();
        var doc = StudioWorkspaceTests.Songs();
        var retained = Guid.NewGuid();
        doc.AddAsset(retained, P4AutomaticBackgroundTests.Solid(0xFFCC3344));
        var edit = new EditSession(doc);
        edit.UpdateLayer(doc.Layers[0].Id, layer => layer.Name = "change");
        edit.Undo();
        edit.ApplySongInfoBatch([Row(doc)], null, _ => { });
        Assert.That(edit.Document.StateEquals(doc), Is.True);
        Assert.That(edit.RedoCount, Is.EqualTo(1));
        Assert.That(edit.UndoCount, Is.Zero);
        var row = Row(doc);
        edit.ApplySongInfoBatch([row with { ReplacementArtwork = P4AutomaticBackgroundTests.Solid(0xFFAABBCC) }],
            null, _ => { });
        Assert.That(edit.Document.Assets.ContainsKey(retained), Is.True);
        Assert.That(edit.Document.Assets.ContainsKey(doc.Find(row.Mapping.ArtworkId).AssetId!.Value), Is.False);
        Assert.That(edit.UndoCount, Is.EqualTo(1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ArtworkReplacementKeepsAssetsReferencedElsewhere(bool usedAsBackground)
    {
        AvaloniaTestHost.EnsureStarted();
        var doc = StudioWorkspaceTests.Songs();
        var row = Row(doc);
        var asset = doc.Find(row.Mapping.ArtworkId).AssetId!.Value;
        if (usedAsBackground) doc.FixedBackgroundAssetId = asset;
        else
        {
            var other = doc.Layers.Last(layer => layer.Kind == LayerKind.Image);
            other.AssetId = asset;
            other.Locked = true;
            other.Visible = false;
        }
        var edit = new EditSession(doc);
        edit.ApplySongInfoBatch([row with { ReplacementArtwork = P4AutomaticBackgroundTests.Solid(0xFFAABBCC) }],
            null, _ => { });
        Assert.That(edit.Document.Assets[asset], Is.SameAs(doc.Assets[asset]));
        Assert.That(edit.Document.Find(row.Mapping.ArtworkId).AssetId, Is.Not.EqualTo(asset));
        Assert.That(edit.Undo(), Is.True);
        Assert.That(edit.Document.StateEquals(doc), Is.True);
    }

    [Test]
    public void LocalizedRoleNamesAreSearchableWithoutRenamingTheModel()
    {
        AvaloniaTestHost.EnsureStarted();
        var doc = StudioWorkspaceTests.Songs();
        var before = doc.Copy();
        var titles = doc.Layers.Where(layer => layer.SongRole == SongRole.Title).Reverse().Select(x => x.Id);
        Assert.That(LayerSearch.Matches(doc, " · 曲名", UiText.DisplayLayerName), Is.EqualTo(titles));
        Assert.That(LayerSearch.Matches(doc, " · title", UiText.DisplayLayerName), Is.EqualTo(titles));
        Assert.That(doc.StateEquals(before), Is.True);
        var custom = doc.Layers.First(layer => layer.SongRole == SongRole.Title);
        custom.Name = "自定 · artist";
        Assert.That(UiText.DisplayLayerName(custom), Is.EqualTo(custom.Name));
        custom.SongRole = SongRole.None;
        Assert.That(UiText.DisplayLayerName(custom), Is.EqualTo(custom.Name));
    }

    private static SongInfoEdit Row(EditorDocument doc)
    {
        var s = SongInfoWorkbench.Suggest(doc, [doc.Layers[0].GroupId!.Value]).Single();
        return new(new(s.GroupId, s.ArtworkId!.Value, s.TitleId!.Value, s.ArtistId!.Value,
            s.CharterId!.Value, s.BadgeId!.Value), new(s.Title, s.Artist, s.Charter, s.Difficulty, s.Level));
    }
}
