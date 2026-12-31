// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.SharpAstro.IO;
using static Axiotypic.Typography.Internal.Planning.ShapePlan;

namespace Axiotypic.Typography.Tests;

public class ShaperTests
{
    private static readonly Tag s_latin = Tag.Parse("latn");
    private static readonly Tag s_arabic = Tag.Parse("arab");

    [Fact]
    public void SubstitutionAndPositionLookupsRunOnAMadeUpFace()
    {
        // Substitution type 4 replaces glyphs 1 and 2 with the ligature 4.
        var substitutions = MadeUpFont.LayoutTableOf((4, [
            1, 8, 1, 14, // Format, coverage offset, one ligature set and its offset
            1, 1, 1, // Coverage: a list of one glyph, 1
            1, 4, // Ligature set: one ligature and its offset
            4, 2, 2, // Ligature glyph, two components, second component
        ]));

        // Position type 2 moves glyph 3 closer to the ligature before it by 80 units.
        var positions = MadeUpFont.LayoutTableOf((2, [
            1, 12, 4, 0, 1, 18, // Format, coverage offset, advance on the first glyph only, one pair set and its offset
            1, 1, 4, // Coverage: a list of one glyph, 4
            1, 3, unchecked((ushort)-80), // Pair set: one pair, its second glyph and the change in advance
        ]));

        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['f'] = 1, ['i'] = 2, ['t'] = 3 },
            [500, 300, 250, 350, 560],
            substitutions,
            positions);
        var plan = new ShapePlan(s_latin, [new PlannedLookup(0, 1)], [new PlannedLookup(0, 1)], []);

        var buffer = Shape(font, plan, "fit", ShapeDirection.LeftToRight);

        Assert.Equal([4u, 3u], buffer.GlyphIds);
        Assert.Equal([0, 2], buffer.Clusters);
        Assert.Equal([-80, 0], buffer.XAdvanceDeltas);
        Assert.Equal([0, 0], buffer.XOffsets);
        Assert.Equal([0, 0], buffer.YOffsets);
    }

    [Fact]
    public void LookupsOutsideThePlanDoNotRun()
    {
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['a'] = 1 },
            [500, 300, 250],
            MadeUpFont.LayoutTableOf(ReplaceOneWith(2)));
        var plan = new ShapePlan(s_latin, [], [], []);

        var buffer = Shape(font, plan, "a", ShapeDirection.LeftToRight);

        Assert.Equal([1u], buffer.GlyphIds);
    }

    [Fact]
    public void ArabicLettersTakeTheFormForTheirPlaceInTheWord()
    {
        // One letter, with a lookup for each form. The plan gives each form its own mask bit.
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['\u0628'] = 1 },
            [500, 300, 300, 300, 300, 300],
            MadeUpFont.LayoutTableOf(ReplaceOneWith(2), ReplaceOneWith(3), ReplaceOneWith(4), ReplaceOneWith(5)));
        var plan = new ShapePlan(
            s_arabic,
            [new PlannedLookup(0, 2), new PlannedLookup(1, 4), new PlannedLookup(2, 8), new PlannedLookup(3, 16)],
            [],
            [
                new(Tag.Parse("isol"), 2),
                new(Tag.Parse("fina"), 4),
                new(Tag.Parse("medi"), 8),
                new(Tag.Parse("init"), 16),
            ]);

        // The result is in visual order, so the last letter comes first.
        Assert.Equal([2u], Shape(font, plan, "\u0628", ShapeDirection.RightToLeft).GlyphIds);
        Assert.Equal([3u, 4u, 5u], Shape(font, plan, "\u0628\u0628\u0628", ShapeDirection.RightToLeft).GlyphIds);
    }

    [Fact]
    public void AnArabicFormThatTheFontLacksDoesNotChangeTheOthers()
    {
        // The plan has only the medial and initial forms, so it has no bit for the other two.
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['\u0628'] = 1 },
            [500],
            MadeUpFont.LayoutTableOf(ReplaceOneWith(4), ReplaceOneWith(5)));
        var plan = new ShapePlan(
            s_arabic,
            [new PlannedLookup(0, 2), new PlannedLookup(1, 4)],
            [],
            [new(Tag.Parse("medi"), 2), new(Tag.Parse("init"), 4)]);

        Assert.Equal([1u, 4u, 5u], Shape(font, plan, "\u0628\u0628\u0628", ShapeDirection.RightToLeft).GlyphIds);
    }

    [Fact]
    public void RightToLeftTextMirrorsBrackets()
    {
        var font = new MadeUpFont(new Dictionary<uint, ushort> { ['('] = 1, [')'] = 2, ['a'] = 3 }, [500]);
        var plan = new ShapePlan(Tag.Parse("hebr"), [], [], []);

        var buffer = Shape(font, plan, "(a", ShapeDirection.RightToLeft);

        Assert.Equal([3u, 2u], buffer.GlyphIds);
        Assert.Equal([1, 0], buffer.Clusters);
    }

    [Fact]
    public void AMarkTakesNoWidthAndJoinsTheClusterOfItsLetter()
    {
        var font = new MadeUpFont(new Dictionary<uint, ushort> { ['e'] = 1, ['\u0301'] = 2 }, [500, 450, 120]);
        var plan = new ShapePlan(s_latin, [], [], []);

        var buffer = Shape(font, plan, "ee\u0301", ShapeDirection.LeftToRight);

        Assert.Equal([1u, 1u, 2u], buffer.GlyphIds);
        Assert.Equal([0, 1, 1], buffer.Clusters);
        Assert.Equal([0, 0, -120], buffer.XAdvanceDeltas);
    }

    [Fact]
    public void MarksAreSortedByClassAndEqualClassesKeepTheirOrder()
    {
        // Acute and grave have class 230, and the dot below has class 220.
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['a'] = 1, ['\u0301'] = 2, ['\u0300'] = 3, ['\u0323'] = 4 }, [500]);
        var plan = new ShapePlan(s_latin, [], [], []);

        foreach (var count in new[] { 1, 50 })
        {
            var text = "a" + string.Concat(Enumerable.Repeat("\u0301\u0300\u0323", count));

            var buffer = Shape(font, plan, text, ShapeDirection.LeftToRight);

            Assert.Equal(
                [1u, .. Enumerable.Repeat(4u, count), .. Enumerable.Range(0, 2 * count).Select(i => i % 2 == 0 ? 2u : 3u)],
                buffer.GlyphIds.ToArray());
        }
    }

    [Fact]
    public void MarksWithNoLetterStartAtTheFirstOfThem()
    {
        // The dot below sorts before the acute. Both still belong to a cluster that starts where the text does.
        var font = new MadeUpFont(new Dictionary<uint, ushort> { ['\u0301'] = 1, ['\u0323'] = 2, ['a'] = 3 }, [500]);
        var plan = new ShapePlan(s_latin, [], [], []);

        var buffer = Shape(font, plan, "\u0301\u0323a\u0301\u0323", ShapeDirection.LeftToRight);

        Assert.Equal([2u, 1u, 3u, 2u, 1u], buffer.GlyphIds);
        Assert.Equal([0, 0, 2, 2, 2], buffer.Clusters);
    }

    [Fact]
    public void AMarkThatIsNewInUnicode18StaysWithItsLetter()
    {
        // U+05C8 has class 10, so it sorts before the acute. Both the order and the cluster must see it as a mark.
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['a'] = 1, ['\u0301'] = 2, ['\u05C8'] = 3 }, [500, 450, 120, 130]);
        var plan = new ShapePlan(s_latin, [], [], []);

        var buffer = Shape(font, plan, "a\u0301\u05C8", ShapeDirection.LeftToRight);

        Assert.Equal([1u, 3u, 2u], buffer.GlyphIds);
        Assert.Equal([0, 0, 0], buffer.Clusters);
        Assert.Equal([0, -130, -120], buffer.XAdvanceDeltas);
    }

    [Fact]
    public void ALongRunOfJoinedLettersKeepsEachStep()
    {
        // Position type 3 joins each letter to the next, 5 units lower. One subtable has the entry and exit anchors.
        var positions = MadeUpFont.LayoutTableOf((3, [
            1, 10, 1, 16, 22, // Format, coverage offset, one glyph, its entry and exit anchor offsets
            1, 1, 1, // Coverage: a list of one glyph, 1
            1, 0, 5, // Entry anchor
            1, 0, 0, // Exit anchor
        ]));
        positions[21] = 1; // The RIGHT_TO_LEFT flag, which makes each letter follow the one after it

        const int Count = 100_000; // A call for each letter would overflow the stack.
        var font = new MadeUpFont(new Dictionary<uint, ushort> { ['a'] = 1 }, [500], positions: positions);
        var plan = new ShapePlan(s_latin, [], [new PlannedLookup(0, 1)], []);

        var buffer = Shape(font, plan, new string('a', Count), ShapeDirection.LeftToRight);

        Assert.Equal(5 * (Count - 1), buffer.YOffsets[0]);
        Assert.Equal(5, buffer.YOffsets[Count - 2]);
        Assert.Equal(0, buffer.YOffsets[Count - 1]);
    }

    [Fact]
    public void AChainThatExceedsThePositionRangeIsRejected()
    {
        // Each joined letter rises by 65,535 units. The 32,769th step no longer fits in a signed 32-bit offset.
        var positions = MadeUpFont.LayoutTableOf((3, [
            1, 10, 1, 16, 22, 1, 1, 1,
            1, 0, 0x8000,
            1, 0, 0x7FFF,
        ]));
        var font = new MadeUpFont(new Dictionary<uint, ushort> { ['a'] = 1 }, [500], positions: positions);
        var plan = new ShapePlan(s_latin, [], [new PlannedLookup(0, 1)], []);

        AssertTooMuchWork(() => Shape(font, plan, new string('a', 32_770), ShapeDirection.LeftToRight));
    }

    [Fact]
    public void EveryMarkOnALetterAttachesToThatLetter()
    {
        // Position type 4 puts mark 2, whose anchor is (10, 10), on letter 1, whose anchor is (100, 200).
        var positions = MadeUpFont.LayoutTableOf((4, [
            1, 12, 18, 1, 24, 36, // Format, coverage offsets for marks and letters, one mark class, two array offsets
            1, 1, 2, // Mark coverage: a list of one glyph, 2
            1, 1, 1, // Letter coverage: a list of one glyph, 1
            1, 0, 6, 1, 10, 10, // Mark array: one mark of class 0, its anchor offset and its anchor
            1, 4, 1, 100, 200, // Letter array: one letter, its anchor offset and its anchor
        ]));
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['a'] = 1, ['\u0301'] = 2 }, [500, 500, 120], positions: positions);
        var plan = new ShapePlan(s_latin, [], [new PlannedLookup(0, 1)], []);

        // Forward, the pen has passed the letter. Backward, it has not reached it.
        var forward = Shape(font, plan, "aa\u0301\u0301", ShapeDirection.LeftToRight);
        Assert.Equal([0, 0, -410, -410], forward.XOffsets);
        Assert.Equal([0, 0, 190, 190], forward.YOffsets);

        var backward = Shape(font, plan, "aa\u0301\u0301", ShapeDirection.RightToLeft);
        Assert.Equal([90, 90, 0, 0], backward.XOffsets);
        Assert.Equal([190, 190, 0, 0], backward.YOffsets);
    }

    [Fact]
    public void SubstitutionsThatChangeTheLengthKeepTheRestOfTheText()
    {
        // Lookup 0 makes glyph 4 from 1 and 2. Lookup 1 makes glyphs 5, 6 and 7 from 3. Lookup 2 removes glyph 8.
        var substitutions = MadeUpFont.LayoutTableOf(
            (4, [1, 8, 1, 14, 1, 1, 1, 1, 4, 4, 2, 2]),
            (2, [1, 8, 1, 14, 1, 1, 3, 3, 5, 6, 7]),
            (2, [1, 8, 1, 14, 1, 1, 8, 0]));
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['f'] = 1, ['i'] = 2, ['x'] = 3, ['-'] = 8, ['a'] = 9, ['\u0301'] = 10 },
            [500],
            substitutions);
        var plan = new ShapePlan(s_latin, [new(0, 1), new(1, 1), new(2, 1)], [], []);

        const int Count = 100; // More text than the buffer holds at first
        var buffer = Shape(font, plan, string.Concat(Enumerable.Repeat("afix-\u0301", Count)), ShapeDirection.LeftToRight);

        Assert.Equal(
            Enumerable.Repeat<uint[]>([9, 4, 5, 6, 7, 10], Count).SelectMany(glyphs => glyphs), buffer.GlyphIds.ToArray());
        Assert.Equal(
            Enumerable.Range(0, Count).Select(i => 6 * i).SelectMany<int, int>(a => [a, a + 1, a + 3, a + 3, a + 3, a + 4]),
            buffer.Clusters.ToArray());
        Assert.Equal(
            Enumerable.Repeat<int[]>([0, 0, 0, 0, 0, -500], Count).SelectMany(advances => advances),
            buffer.XAdvanceDeltas.ToArray());
    }

    [Fact]
    public void AMarkAfterALigatureJoinsItsCluster()
    {
        // The accent belongs to the i. When the i becomes part of the ligature, its accent has to follow.
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['f'] = 1, ['i'] = 2, ['\u0301'] = 3 },
            [500],
            MadeUpFont.LayoutTableOf((4, [1, 8, 1, 14, 1, 1, 1, 1, 4, 4, 2, 2])));
        var plan = new ShapePlan(s_latin, [new PlannedLookup(0, 1)], [], []);

        var buffer = Shape(font, plan, "fi\u0301\u0301fi\u0301", ShapeDirection.LeftToRight);

        Assert.Equal([4u, 3u, 3u, 4u, 3u], buffer.GlyphIds);
        Assert.Equal([0, 0, 0, 4, 4], buffer.Clusters);
    }

    [Fact]
    public void MovingTheGapChargesEachSlotItCopies()
    {
        var buffer = new ShapeBuffer();
        buffer.AddText("ABCD");
        buffer.StartLimits();
        buffer.ReplaceWithSequence(0, [], []);

        // The next deletion has to move B, C and D across the gap left by A.
        buffer.Spend(ShapeBuffer.MinimumWork - 2);
        var error = Assert.Throws<TypographyException>(() => buffer.ReplaceWithSequence(2, [], []));
        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(error.Diagnostics).Code);
    }

    [Fact]
    public void MergingTheLastLigatureClusterChargesItsTrailingMarks()
    {
        var buffer = new ShapeBuffer();
        buffer.AddText("AB");
        buffer.Add(0x301, 1);
        buffer.Add(0x301, 1);
        buffer.StartLimits();

        // The ligature takes both letters and extends the first cluster over both accents.
        buffer.Spend(ShapeBuffer.MinimumWork - 1);
        var error = Assert.Throws<TypographyException>(() => buffer.Ligate([0, 1], 3, null));
        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(error.Diagnostics).Code);
    }

    [Fact]
    public void AFontThatMultipliesGlyphsWithoutEndIsRejected()
    {
        // Each lookup turns glyph 1 into 16 of itself, so the fourth would make 65,536 from one letter.
        ushort[] sixteen = [1, 8, 1, 14, 1, 1, 1, 16, .. Enumerable.Repeat<ushort>(1, 16)];
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['a'] = 1 },
            [500],
            MadeUpFont.LayoutTableOf((2, sixteen), (2, sixteen), (2, sixteen), (2, sixteen)));

        var allowed = new ShapePlan(s_latin, [new(0, 1), new(1, 1), new(2, 1)], [], []);
        Assert.Equal(4096, Shape(font, allowed, "a", ShapeDirection.LeftToRight).Length);

        var tooMany = new ShapePlan(s_latin, [new(0, 1), new(1, 1), new(2, 1), new(3, 1)], [], []);
        AssertTooMuchWork(() => Shape(font, tooMany, "a", ShapeDirection.LeftToRight));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    public void AChainOfLookupsWorksOrIsRejected(int nested)
    {
        // Each lookup runs the next one at the same glyph, and the last one replaces the glyph.
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['a'] = 1 },
            [500],
            MadeUpFont.LayoutTableOf(
                [.. Enumerable.Range(1, nested).Select(next => RunAtOne((ushort)next)), ReplaceOneWith(2)]));
        var plan = new ShapePlan(s_latin, [new PlannedLookup(0, 1)], [], []);

        // Stopping without an error would leave the wrong glyph in the text.
        if (nested <= 6)
        {
            Assert.Equal([2u], Shape(font, plan, "a", ShapeDirection.LeftToRight).GlyphIds);
        }
        else
        {
            AssertTooMuchWork(() => Shape(font, plan, "a", ShapeDirection.LeftToRight));
        }
    }

    [Fact]
    public void AContextLookupThatRunsItselfIsRejected()
    {
        var font = new MadeUpFont(
            new Dictionary<uint, ushort> { ['a'] = 1 }, [500], MadeUpFont.LayoutTableOf(RunAtOne(0)));
        var plan = new ShapePlan(s_latin, [new PlannedLookup(0, 1)], [], []);

        AssertTooMuchWork(() => Shape(font, plan, "a", ShapeDirection.LeftToRight));
    }

    [Fact]
    public void AFontThatRunsTooManyLookupsIsRejected()
    {
        // Two levels of 128 calls run 128 + 16,384 lookups from one letter, and the limit is 16,384. With 127 calls
        // they run 16,256.
        var plan = new ShapePlan(s_latin, [new PlannedLookup(0, 1)], [], []);

        Assert.Equal([1u], Shape(Wide(127), plan, "a", ShapeDirection.LeftToRight).GlyphIds);
        AssertTooMuchWork(() => Shape(Wide(128), plan, "a", ShapeDirection.LeftToRight));

        static MadeUpFont Wide(int calls)
        {
            return new(
                new Dictionary<uint, ushort> { ['a'] = 1 },
                [500],
                MadeUpFont.LayoutTableOf(
                    RunAtOne([.. Enumerable.Repeat<ushort>(1, calls)]),
                    RunAtOne([.. Enumerable.Repeat<ushort>(2, calls)]),
                    ReplaceOneWith(1)));
        }
    }

    [Fact]
    public void ACharacterOutsideTheBasicPlaneIsNotConfusedWithAnother()
    {
        // U+1041A ends in the same 16 bits as the letter A.
        var font = new MadeUpFont(new Dictionary<uint, ushort> { ['A'] = 1, [0x1041B] = 2 }, [500]);
        var plan = new ShapePlan(s_latin, [], [], []);

        var buffer = Shape(font, plan, "\U0001041AA\U0001041B", ShapeDirection.LeftToRight);

        Assert.Equal([0u, 1u, 2u], buffer.GlyphIds);
        Assert.Equal([0, 2, 3], buffer.Clusters);
    }

    [Fact]
    public void AGlyphPastTheEndOfTheMetricsHasTheLastWidth()
    {
        var metrics = new HorizontalMetrics([500, 300]);

        Assert.Equal(500, metrics.GetAdvanceWidth(0));
        Assert.Equal(300, metrics.GetAdvanceWidth(1));
        Assert.Equal(300, metrics.GetAdvanceWidth(uint.MaxValue));
        Assert.Throws<ArgumentException>(() => new HorizontalMetrics([]));
    }

    // Substitution type 1, format 2, for glyph 1.
    private static (ushort Type, ushort[] Subtable) ReplaceOneWith(ushort glyph)
    {
        return (1, [2, 8, 1, glyph, 1, 1, 1]);
    }

    // Substitution type 5, format 3, for glyph 1. It runs each of the given lookups at that glyph.
    private static (ushort Type, ushort[] Subtable) RunAtOne(params ushort[] lookups)
    {
        var coverageOffset = (ushort)(8 + (4 * lookups.Length));
        return (5, [
            3, 1, (ushort)lookups.Length, coverageOffset, .. lookups.SelectMany<ushort, ushort>(lookup => [0, lookup]), 1, 1, 1]);
    }

    private static void AssertTooMuchWork(Func<object> shape)
    {
        var exception = Assert.Throws<TypographyException>(shape);
        Assert.Equal(TextDiagnosticCode.LimitExceeded, Assert.Single(exception.Diagnostics).Code);
    }

    private static ShapeBuffer Shape(ShapingFont font, ShapePlan plan, string text, ShapeDirection direction)
    {
        var buffer = new ShapeBuffer { Direction = direction };
        buffer.AddText(text);
        Shaper.Shape(font, plan, buffer);
        return buffer;
    }
}
