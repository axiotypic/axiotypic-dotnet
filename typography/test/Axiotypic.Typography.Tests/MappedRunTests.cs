// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.SharpAstro.IO;
using Axiotypic.Typography.Internal.Unicode;
using Meziantou.Framework;

namespace Axiotypic.Typography.Tests;

public class MappedRunTests
{
    [Fact]
    public void ASingleScalarHasTheSameSourceAloneAndInARun()
    {
        Assert.True(SourceText.TryCreate("A\U0001F4C8\u00E9", out var source, out _));
        var font = CoverageFont.Of("\U0001F4C8e\u0301");

        var supplementary = MappedRun.Create(source, new(new(1, 2), "Latn"), font);
        var missing = MappedRun.Create(source, new(new(3, 1), "Latn"), font);
        var together = MappedRun.Create(source, Assert.Single(source.SplitRuns()), font);

        Assert.Equal([new(0x1F4C8, 1, new(1, 2))], supplementary.Characters);
        Assert.Equal([new('e', 3, new(3, 1)), new(0x301, 3, new(3, 1))], missing.Characters);
        Assert.Equal([new('A', 0, new(0, 1)), .. supplementary.Characters, .. missing.Characters], together.Characters);
    }

    [Fact]
    public void ComposedFormMatchesTheUnicodeTestFile()
    {
        // The face has each character that normalization form C keeps.
        var rows = NormalizationRows();
        var changed = rows.Where(row => IsOne(row[0]) && row[0] != row[1]).Select(row => row[0]).ToHashSet();
        var font = new CoverageFont(scalar => !changed.Contains(char.ConvertFromUtf32((int)scalar)));

        Assert.All(rows, row =>
        {
            Assert.All(row[..3], text => Assert.Equal(row[1], Normalize(text, font)));
            Assert.All(row[3..], text => Assert.Equal(row[3], Normalize(text, font)));
        });
    }

    [Fact]
    public void DecomposedFormMatchesTheUnicodeTestFile()
    {
        // The face has only characters without parts.
        var rows = NormalizationRows();
        var changed = rows.Where(row => IsOne(row[0]) && row[0] != row[2]).Select(row => row[0]).ToHashSet();
        var font = new CoverageFont(scalar => !changed.Contains(char.ConvertFromUtf32((int)scalar)));

        Assert.All(rows, row =>
        {
            Assert.All(row[..3], text => Assert.Equal(row[2], Normalize(text, font)));
            Assert.All(row[3..], text => Assert.Equal(row[4], Normalize(text, font)));
        });
    }

    [Theory]
    [InlineData("\u00E9", "e\u0301", "\u00E9")] // Only the composed letter
    [InlineData("\u00E9", "\u00E9", "\u00E9")]
    [InlineData("e\u0301", "\u00E9", "e\u0301")] // Only the letter and the mark
    [InlineData("e\u0301", "e\u0301", "e\u0301")]
    [InlineData("e\u0301\u00E9", "e\u0301", "\u00E9")] // Both
    [InlineData("", "\u00E9", "\u00E9")] // Neither, so the text stays as it is
    [InlineData("", "e\u0301", "e\u0301")]
    [InlineData("e", "\u00E9", "\u00E9")] // The letter alone would lose the accent
    [InlineData("\u212B\u00C5", "\u212B", "\u212B")] // The angstrom sign has a glyph of its own
    [InlineData("\u00C5", "\u212B", "\u00C5")]
    [InlineData("A\u030A", "\u212B", "A\u030A")]
    [InlineData("a\u00E1\u0301\u0304", "a\u0301\u0304", "\u00E1\u0304")] // No letter has both of these marks
    [InlineData("\u00E9\u0323", "\u00E9\u0323", "\u00E9\u0323")] // Without the acute, the letter cannot be split
    [InlineData("\u0301", "\u00E9\u0323", "\u00E9\u0323")] // Nor without the letter
    [InlineData("\u1E69", "s\u0307\u0323", "\u1E69")] // Both marks at once, but neither alone
    [InlineData("\u1E69", "\u1E61\u0323", "\u1E69")]
    [InlineData("\u1E69\u0308", "s\u0307\u0308\u0323", "\u1E69\u0308")]
    [InlineData("\u1EAD\u00E2\u0323", "a\u0302\u0323", "\u1EAD")] // Three parts are better than two and a mark
    [InlineData("\u00E2\u0323", "a\u0302\u0323", "\u00E2\u0323")]
    [InlineData("\u1EADa\u0323\u0301\u0302", "a\u0323\u0301\u0302", "a\u0323\u0301\u0302")] // The acute is in the way
    [InlineData("\u022F\u1ED9o\u0323\u0302", "o\u0323\u0307\u0302", "\u022F\u0323\u0302")] // A form given up stays given up
    [InlineData("s\u0323\u0307\u1E69", "s\u0323\u034F\u0307", "s\u0323\u034F\u0307")] // Also with an invisible character between
    [InlineData("\u1E4F\u1ECD\u0303\u0308\u0323", "\u1E4F\u0323\u200D", "\u1ECD\u0303\u0308\u200D")] // No glyph for the joiner
    [InlineData("\uAC01", "\u1100\u1161\u11A8", "\uAC01")] // A Korean syllable from three letters
    [InlineData("\u1100\u1161\u11A8", "\uAC01", "\u1100\u1161\u11A8")]
    [InlineData("\uAC00\u11A8", "\uAC01", "\uAC00\u11A8")]
    [InlineData("\U0001109A", "\U00011099\U000110BA", "\U0001109A")] // Outside the basic plane
    [InlineData("e\u00E9\u0301", "e\u034F\u0301", "e\u034F\u0301")] // An invisible character keeps the mark apart
    [InlineData("e\u0301\u200C\u0344", "\u00E9\u200C\u0344", "e\u0301\u200C\u0344")] // Each side has its own form
    [InlineData("e\u0301\u034F\u0344", "\u00E9\u034F\u0344", "e\u0301\u034F\u0344")]
    [InlineData("2\u03BC", "\u00B2\u00B5", "\u00B2\u00B5")] // Similar characters are not the same
    [InlineData("fi", "\uFB01", "\uFB01")]
    public void TheFormDependsOnTheFace(string face, string text, string expected)
    {
        Assert.Equal(expected, Normalize(text, CoverageFont.Of(face)));
    }

    [Fact]
    public void AMarkThatMovesKeepsItsOriginalPlace()
    {
        // The dot below sorts before the acute. The composed letter has both of its parts, and so the dot between them.
        var sorted = Map("xa\u0301\u0323", CoverageFont.Of("xa\u0301\u0323"));
        Assert.Equal([new('x', 0, new(0, 1)), new('a', 1, new(1, 1)), new(0x323, 1, new(3, 1)), new(0x301, 1, new(2, 1))], sorted.Characters);

        var composed = Map("a\u0323\u0301", CoverageFont.Of("\u00E1\u0323"));
        Assert.Equal([new(0xE1, 0, new(0, 3)), new(0x323, 0, new(1, 1))], composed.Characters);
    }

    [Fact]
    public void TheSelectorUsesTheOriginalBaseBeforeNormalization()
    {
        // The ordinary map has only Å. The variant map has the angstrom sign with VS16.
        var file = LayoutFont.Create(500, 410, 420);
        byte[] variants =
        [
            0, 14, 0, 0, 0, 30, 0, 0, 0, 1,
            0, 0xFE, 0x0F, 0, 0, 0, 0, 0, 0, 0, 21,
            0, 0, 0, 1, 0, 0x21, 0x2B, 0, 2,
        ];
        file.Tables["cmap"] = TrueTypeFile.CharacterMap(
            (3, 1, TrueTypeFile.Segments((0xC5, 0xC5, 1))), (0, 5, variants));
        var face = file.Load();

        // Without a matching selector the base still normalizes to the character in the ordinary map.
        Assert.Equal(
            [new(0xC5, 0, new(0, 1)), new(0xFE0E, 0, new(1, 1))],
            Map("\u212B\uFE0E", face.ShapingFont).Characters);
        var line = TextLayout.SingleLine("\u212B\uFE0F", new(face, 1000), TestContext.Current.CancellationToken);
        var run = Assert.Single(line.Runs);
        Assert.Empty(line.Diagnostics);
        Assert.Equal(2, Assert.Single(run.Glyphs).GlyphId);
        Assert.Equal(new TextRange(0, 2), Assert.Single(run.TextRanges));
        Assert.Equal(420, line.Advance);
    }

    [Fact]
    public void AWholeRunCanBeReusedAndAPartRetainsItsOriginalPosition()
    {
        var run = Map("ae\u0301b", CoverageFont.Of("a\u00E9b"));

        Assert.Same(run, run.Slice(0, run.Characters.Length));
        var part = run.Slice(1, 2);
        Assert.Equal(new SourceRange(1, 2), part.Run.Source);
        Assert.Equal(new MappedCharacter(0xE9, 1, new(1, 2)), Assert.Single(part.Characters));
    }

    [Fact]
    public void AnInvisibleCharacterKeepsItsRange()
    {
        // The face has none of the invisible ones. A joiner and a selector belong to the letter before them.
        var run = Map("a\u200Cb\u200Dc\uFE0F\u00ADd\u200B", CoverageFont.Of("abcd"));

        Assert.Equal(
            [
                new('a', 0, new(0, 1)), new(0x200C, 1, new(1, 1)), new('b', 2, new(2, 1)), new(0x200D, 2, new(3, 1)),
                new('c', 4, new(4, 1)), new(0xFE0F, 4, new(5, 1)), new(0xAD, 6, new(6, 1)), new('d', 7, new(7, 1)),
                new(0x200B, 8, new(8, 1)),
            ],
            run.Characters);
    }

    [Theory]
    [InlineData("\u0301\u0323a", new[] { 0, 0, 2 }, new[] { 0, 2, 0, 2, 2, 1 })] // Marks at the start
    [InlineData("A\U0001F4C8\u0301B", new[] { 0, 1, 1, 4 }, new[] { 0, 1, 1, 3, 1, 3, 4, 1 })] // Outside the basic plane
    [InlineData("\U0001F468\u200D\U0001F469!", new[] { 0, 0, 0, 5 }, new[] { 0, 5, 0, 5, 0, 5, 5, 1 })] // One emoji
    [InlineData("\n\u0301a", new[] { 0, 0, 2 }, new[] { 0, 2, 0, 2, 2, 1 })] // A mark on a control character
    public void EachGlyphMapsToItsText(string text, int[] clusters, int[] startsAndLengths)
    {
        var expected = startsAndLengths.Chunk(2).Select(range => new SourceRange(range[0], range[1]));

        var run = Map(text, new CoverageFont(_ => true));

        foreach (var direction in new[] { ShapeDirection.LeftToRight, ShapeDirection.RightToLeft })
        {
            var buffer = Shape(run, new CoverageFont(_ => true), direction);
            var inTextOrder = direction == ShapeDirection.LeftToRight;

            Assert.Equal(inTextOrder ? clusters : clusters.Reverse(), buffer.Clusters.ToArray());
            Assert.Equal(inTextOrder ? expected : expected.Reverse(), run.GetGlyphSources(buffer));
        }
    }

    [Fact]
    public void AStyleInsideAClusterDoesNotStopTheLetterFromJoiningItsMark()
    {
        Assert.True(SourceText.TryCreate("ae\u0301b", out var source, out _));
        var font = CoverageFont.Of("aeb\u00E9\u0301");

        var runs = source.SplitRuns(2).Select(run => MappedRun.Create(source, run, font)).ToArray();

        Assert.Equal(2, runs.Length);
        Assert.Equal([new('a', 0, new(0, 1)), new(0xE9, 1, new(1, 2))], runs[0].Characters);
        Assert.Equal([new('b', 3, new(3, 1))], runs[1].Characters);
        Assert.Equal([new SourceRange(3, 1)], runs[1].GetGlyphSources(Shape(runs[1], font, ShapeDirection.LeftToRight)));
    }

    [Fact]
    public void AStyleAtANonJoinerKeepsEveryCharacter()
    {
        Assert.True(SourceText.TryCreate("a\u200C\u0301b", out var source, out _));
        var font = CoverageFont.Of("ab\u0301");

        var runs = source.SplitRuns(1, 3).Select(run => MappedRun.Create(source, run, font)).ToArray();

        Assert.Equal(3, runs.Length);
        Assert.Equal([new('a', 0, new(0, 1))], runs[0].Characters);
        Assert.Equal([new(0x200C, 1, new(1, 1)), new(0x301, 1, new(2, 1))], runs[1].Characters);
        Assert.Equal([new('b', 3, new(3, 1))], runs[2].Characters);
        Assert.Equal([new(1, 2), new(1, 2)], runs[1].GetGlyphSources(Shape(runs[1], font, ShapeDirection.LeftToRight)));
    }

    [Fact]
    public void ALigatureHasTheRangeOfAllItsParts()
    {
        // Substitution type 4 makes glyph 5 from f, f and i. The accent on the i stays a glyph of its own. The first
        // ligature makes the text shorter before the second one.
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['o'] = 1, ['f'] = 2, ['i'] = 3, ['\u0323'] = 4 },
            [500],
            MadeUpFont.LayoutTableOf((4, [1, 8, 1, 14, 1, 1, 2, 1, 4, 5, 3, 2, 3])));
        Assert.True(SourceText.TryCreate("offioffi\u0323o", out var source, out _));
        var run = MappedRun.Create(source, Assert.Single(source.SplitRuns()), font);

        var buffer = Shape(run, font, ShapeDirection.LeftToRight, new ShapePlan.PlannedLookup(0, 1));
        var sources = run.GetGlyphSources(buffer);

        Assert.Equal([1u, 5u, 1u, 5u, 4u, 1u], buffer.GlyphIds);
        Assert.Equal([new(0, 1), new(1, 3), new(4, 1), new(5, 4), new(5, 4), new(9, 1)], sources);
        Assert.Equal([5, 6, 7], source.GraphemesIn(sources[3]));
    }

    [Theory]
    [InlineData("-ab", 2)]
    [InlineData("a-b", 2)]
    [InlineData("ab-", 1)]
    public void TextWithoutAGlyphStaysInARange(string text, int split)
    {
        // Substitution type 2 removes the hyphen.
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['a'] = 1, ['b'] = 2, ['-'] = 3 },
            [500],
            MadeUpFont.LayoutTableOf((2, [1, 8, 1, 14, 1, 1, 3, 0])));
        var run = Map(text, font);

        var sources = run.GetGlyphSources(Shape(run, font, ShapeDirection.LeftToRight, new ShapePlan.PlannedLookup(0, 1)));

        Assert.Equal([new(0, split), new(split, 3 - split)], sources);
    }

    [Fact]
    public void RandomTextKeepsItsMeaningAndItsRanges()
    {
        // Letters, marks of several classes, Korean, Indic and emoji parts, invisible characters and controls.
        int[] alphabet =
        [
            'a', 'e', 's', 0xE9, 0x1EAD, 0x1E69, 0x212B, 0x301, 0x302, 0x307, 0x308, 0x323, 0x327, 0x345, 0x34F, 0x200C,
            0x200D, 0xFE0F, 0xAD, '\n', ' ', '(', 0x3B1, 0x390, 0x436, 0x5D0, 0x5B8, 0x5C1, 0x1100, 0x1161, 0x11A8, 0xAC00,
            0x915, 0x94D, 0x93F, 0x958, 0x1019, 0x102C, 0x1F468, 0x1F3FD, 0x1F1E6, 0x11099, 0x110BA, 0xF900, 0x600,
        ];
        var random = new GeneratedNumbers(109);
        for (var round = 0; round < 5_000; round++)
        {
            var text = string.Concat(
                Enumerable.Range(0, 1 + random.Next(11)).Select(_ => char.ConvertFromUtf32(alphabet[random.Next(alphabet.Length)])));

            // Each round has another face, which lacks about a quarter of the characters.
            var face = (ulong)round << 32;
            var font = new CoverageFont(scalar => new GeneratedNumbers(face | scalar).Next(4) > 0);
            Assert.True(SourceText.TryCreate(text, out var source, out _));

            var end = 0;
            var mapped = new StringBuilder();
            foreach (var run in source.SplitRuns(random.Next(text.Length), text.Length))
            {
                Assert.Equal(end, run.Source.Start);
                end = run.Source.End;
                var result = MappedRun.Create(source, run, font);
                AppendTo(mapped, result);
                AssertRanges(result, font);
            }

            Assert.Equal(text.Length, end);
            Assert.Equal(
                UnicodeNormalization.Normalize(text, NormalizationForm.FormD),
                UnicodeNormalization.Normalize(mapped.ToString(), NormalizationForm.FormD));
        }
    }

    [Fact]
    public void ALongRunOfMarksKeepsItsRanges()
    {
        // Quadratic work on 150,000 marks would take minutes, and a call for each mark would overflow the stack.
        const int Count = 50_000;
        var marks = string.Concat(Enumerable.Repeat("\u0301\u0323\u0345", Count));

        foreach (var text in new[] { "a" + marks, marks, string.Concat(Enumerable.Repeat("a\u0302\u0323", Count)) })
        {
            var font = new CoverageFont(scalar => scalar != 0x1EA1);
            var run = Map(text, font);

            AssertRanges(run, font);
        }
    }

    // The ranges of the clusters, and those of the glyphs, cover the run from end to end. Shaping keeps the clusters.
    private static void AssertRanges(MappedRun run, ShapingFont font)
    {
        var buffer = Shape(run, font, ShapeDirection.LeftToRight);
        Assert.Equal(run.Characters.Select(character => character.Cluster), buffer.Clusters.ToArray());
        Assert.Equal(run.Characters.Select(character => font.GetGlyphId(character.Scalar)), buffer.GlyphIds.ToArray());

        var end = run.Run.Source.Start;
        foreach (var cluster in run.Characters.Zip(run.GetGlyphSources(buffer)).GroupBy(pair => pair.Second))
        {
            Assert.Equal(end, cluster.Key.Start);
            Assert.Equal(cluster.Key.Start, cluster.First().First.Cluster);
            end = cluster.Key.End;

            // Together, the characters of a cluster come from the whole cluster and from nothing else.
            var position = cluster.Key.Start;
            foreach (var source in cluster.Select(pair => pair.First.Source).OrderBy(source => source.Start))
            {
                Assert.InRange(source.Start, cluster.Key.Start, position);
                position = Math.Max(position, source.End);
            }

            Assert.Equal(end, position);
        }

        Assert.Equal(run.Run.Source.End, end);
    }

    private static string[][] NormalizationRows()
    {
        var rows = UnicodeDataFile.ReadLines("NormalizationTest.txt")
            .Where(fields => fields.Length > 4)
            .Select(fields => fields[..5].Select(UnicodeDataFile.ParseText).ToArray())
            .ToArray();
        Assert.Equal(20_171, rows.Length);
        return rows;
    }

    private static bool IsOne(string text)
    {
        return text.Length == (char.IsHighSurrogate(text[0]) ? 2 : 1);
    }

    private static string Normalize(string text, ShapingFont font)
    {
        Assert.True(SourceText.TryCreate(text, out var source, out _));
        var result = new StringBuilder();
        foreach (var run in source.SplitRuns())
        {
            AppendTo(result, MappedRun.Create(source, run, font));
        }

        return result.ToString();
    }

    private static void AppendTo(StringBuilder text, MappedRun run)
    {
        foreach (var character in run.Characters)
        {
            text.Append(new Rune(character.Scalar));
        }
    }

    private static MappedRun Map(string text, ShapingFont font)
    {
        Assert.True(SourceText.TryCreate(text, out var source, out _));
        return MappedRun.Create(source, Assert.Single(source.SplitRuns()), font);
    }

    private static ShapeBuffer Shape(
        MappedRun run, ShapingFont font, ShapeDirection direction, params ShapePlan.PlannedLookup[] substitutions)
    {
        var buffer = new ShapeBuffer { Direction = direction };
        run.AddTo(buffer);
        Shaper.Shape(font, new ShapePlan(Tag.Parse("latn"), [.. substitutions], [], []), buffer);
        return buffer;
    }
}
