// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Meziantou.Framework;

namespace Axiotypic.MachineLearning;

public sealed class WordCounterTests
{
    private const string InvariantVariable = "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT";

    private static readonly string[] s_cats = ["The cat sat.", "The cat sat on the mat.", "Dogs bark"];

    private static readonly JsonElement s_reference = ReferenceFile.Load("word_counts.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EachWordGetsAColumnInOrderOfItsCodes()
    {
        var counter = Transforms.CountWords().Fit(s_cats);
        Assert.Equal(["bark", "cat", "dogs", "mat", "on", "sat", "the"], counter.Words);
        Assert.Equal(7, counter.FeatureCount);
        Assert.Equal(UnicodeProperties.UnicodeVersion, counter.UnicodeVersion);
        Assert.Equal(WordCounter.CurrentUnicodeVersion, counter.UnicodeVersion);

        var counts = counter.Transform(s_cats);
        Assert.Equal((3, 7), (counts.RowCount, counts.ColumnCount));
        Assert.Equal([0, 1, 0, 0, 0, 1, 1], Row(counts, 0));
        Assert.Equal([0, 1, 0, 1, 1, 1, 2], Row(counts, 1));
        Assert.Equal([1, 0, 1, 0, 0, 0, 0], Row(counts, 2));

        // Only the counts that are not zero are stored.
        Assert.Equal(10, counts.StoredCount);
    }

    [Fact]
    public void NewDocumentsUseTheSameColumns()
    {
        var counter = Transforms.CountWords().Fit(s_cats);
        var counts = counter.Transform(["the the bird", "", "Birds!", "BARK the bark"]);
        Assert.Equal([0, 0, 0, 0, 0, 0, 2], Row(counts, 0));
        Assert.Equal(new double[7], Row(counts, 1));
        Assert.Equal(new double[7], Row(counts, 2));
        Assert.Equal([2, 0, 0, 0, 0, 0, 1], Row(counts, 3));

        var none = counter.Transform([]);
        Assert.Equal((0, 7), (none.RowCount, none.ColumnCount));
    }

    [Fact]
    public void RareWordsAreLeftOut()
    {
        // "on" and "mat" occur in one document. So does the second "the", but the word itself occurs in two.
        var counter = Transforms.CountWords(minDocuments: 2).Fit(s_cats);
        Assert.Equal(["cat", "sat", "the"], counter.Words);
        Assert.Equal([1, 1, 2], Row(counter.Transform(s_cats), 1));

        // A word that repeats in one document still occurs in one document.
        Assert.Equal(["b"], Transforms.CountWords(2).Fit(["a a a b", "b"]).Words);
    }

    [Fact]
    public void LearningTheVocabularyDoesNotStoreEveryDocumentWordPair()
    {
        var plan = Transforms.CountWords(minDocuments: 2);
        string[] documents = [.. Enumerable.Repeat("a b c d e f g h", 4096)];
        var before = AllocationCounter.Start();
        var fitted = plan.Fit(documents);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(8, fitted.FeatureCount);
        // Even a single int per document and word would take 128 KiB.
        Assert.True(bytes < 64 * 1024, $"Fitting eight words allocated {bytes} bytes.");
    }

    [Fact]
    public void TransformAvoidsAnExtraCopyOfTheEntries()
    {
        string[] documents = [.. Enumerable.Repeat("h g f e d c b a", 4096)];
        var counter = Transforms.CountWords().Fit(documents);
        Assert.Equal(4096 * 8, counter.Transform(documents).StoredCount);

        // Each copy of the columns and counts takes 384 KiB. Allow two for the growing lists, one for the matrix
        // and another 192 KiB for row offsets and overhead.
        var bytes = AllocationCounter.Allocated(() => counter.Transform(documents));
        Assert.InRange(bytes, 0, (3 * 384 + 192) * 1024);
    }

    [Fact]
    public void FilteringWordsKeepsTheCountsOfLaterDocuments()
    {
        string[] documents = ["rare", "z z a", "", "new", "a z a"];
        var (counter, counts) = Transforms.CountWords(2).FitAndCount(documents, Token);
        Assert.Equal(["a", "z"], counter.Words);
        Assert.Equal([0, 0, 2, 2, 2, 4], counts.RowOffsets.ToArray());
        Assert.Equal([0, 1, 0, 1], counts.ColumnIndices.ToArray());
        Assert.Equal([1, 2, 2, 1], counts.Values.ToArray());
    }

    [Fact]
    public void TheOrderOfTheDocumentsDoesNotChangeTheColumns()
    {
        var words = Transforms.CountWords().Fit(s_cats).Words;
        int[][] orders = [[0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
        Assert.All(orders, order =>
            Assert.Equal(words, Transforms.CountWords().Fit([.. order.Select(i => s_cats[i])]).Words));
    }

    [Theory]
    [InlineData("don't", "don", "t")]
    [InlineData("e-mail snake_case", "case", "e", "mail", "snake")]
    [InlineData("3rd 42 x2", "3rd", "42", "x2")]
    [InlineData("a b", "a", "b")]
    [InlineData("CAF\u00c9 cafe\u0301 Cafe\u0301", "caf\u00e9")]
    // Two marks in either order.
    [InlineData("a\u0323\u0301 a\u0301\u0323 \u1ea1\u0301", "\u1ea1\u0301")]
    // Only the small letter has a character that includes its mark.
    [InlineData("H\u0331 \u1e96", "\u1e96")]
    // The sign for the ångström is a letter with a ring.
    [InlineData("\u212b \u00c5 A\u030a", "\u00e5")]
    // Lower case keeps the dot of a capital I that has one, and i and ı are different letters.
    [InlineData("I\u0307 \u0130 I \u0131", "i", "i\u0307", "\u0131")]
    // A capital sigma has another small letter at the end of a word.
    [InlineData("\u039f\u0394\u039f\u03a3 \u03bf\u03b4\u03bf\u03c2 \u039f\u0394\u039f\u03a3'\u0391", "\u03b1", "\u03bf\u03b4\u03bf\u03c2")]
    [InlineData("STRASSE Stra\u00dfe", "strasse", "stra\u00dfe")]
    // Vowel signs belong to the letter before them.
    [InlineData("\u0939\u093f\u0928\u094d\u0926\u0940", "\u0939\u093f\u0928\u094d\u0926\u0940")]
    // A mark at the start belongs to no letter.
    [InlineData("\u0301x", "x")]
    // After a digit, a mark is part of the word.
    [InlineData("3\u0301 3", "3", "3\u0301")]
    // Digits of any script count, but not fractions, superscripts or Roman numerals.
    [InlineData("\u0663\u0664 \u00bd x\u00b2 \u2163", "x", "\u0663\u0664")]
    // A soft hyphen is not visible, but it ends a word.
    [InlineData("co\u00adop", "co", "op")]
    // One letter that takes two chars, and one that is not part of a pair.
    [InlineData("\U00010400b", "\U00010428b")]
    [InlineData("a\ud801b\udc28c \ud801", "a", "b", "c")]
    // UTF-16 puts a pair before U+FB01. The ligature stays, because it is not an equal form of two letters.
    [InlineData("\ufb01 \U00010428", "\U00010428", "\ufb01")]
    public void AWordIsLettersWithTheirMarksAndDigits(string text, params string[] words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var counter = Transforms.CountWords().Fit([text]);
        Assert.Equal(words, counter.Words);

        // Every word is itself one word, so a saved list can be checked.
        Assert.All(words, word => Assert.True(WordReader.IsFoldedWord(word)));
        Assert.Equal(Enumerable.Repeat(1.0, words.Length), Row(counter.Transform([string.Join(' ', words)]), 0));
    }

    [Fact]
    public void TheWordsAndCountsMatchTheReference()
    {
        string[] documents = [.. Strings("documents")];
        var counter = Transforms.CountWords().Fit(documents);
        Assert.Equal(Strings("words"), counter.Words);

        var counts = counter.Transform(documents);
        var row = 0;
        foreach (var expected in s_reference.GetProperty("counts").EnumerateArray())
        {
            var actual = counts.RowColumns(row).ToArray().Zip(counts.RowValues(row).ToArray(),
                (column, count) => (counter.Words[column], count));
            Assert.Equal(expected.EnumerateObject().Select(word => (word.Name, word.Value.GetDouble())).ToHashSet(),
                actual.ToHashSet());
            row++;
        }

        Assert.Equal(documents.Length, row);
    }

    [Fact]
    public void EveryLetterHasOneFormThatFoldingKeeps()
    {
        // The counters rely on this to look a word up before they fold it, and to check the words of a file.
        var letters = 0;
        for (var code = 0; code <= 0x10FFFF; code++)
        {
            if (!Rune.IsValid(code))
            {
                continue;
            }

            var text = char.ConvertFromUtf32(code);
            var apart = UnicodeNormalization.Normalize(text, NormalizationForm.FormD);
            var isWord = new WordReader(text).TryRead(out var word);
            Assert.True(isWord == new WordReader(apart).TryRead(out var wordApart), $"U+{code:X4}");
            if (isWord)
            {
                letters++;
                Assert.True(word.Length == text.Length && wordApart.Length == apart.Length, $"U+{code:X4}");
                var folded = WordReader.Fold(word);
                Assert.True(WordReader.IsFoldedWord(folded) && WordReader.Fold(wordApart) == folded, $"U+{code:X4}");
            }
        }

        Assert.True(letters > 130_000);
    }

    [Fact]
    public void TheCultureDoesNotChangeTheWords()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.SkipUnless("I".ToLower(CultureInfo.CurrentCulture)[0] == '\u0131', "The Turkish culture is not installed.");
            CheckWordsThatDependOnGlobalization();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void WordsThatDependOnGlobalization()
    {
        if (Environment.GetEnvironmentVariable(InvariantVariable) == "1")
        {
            // Invariant mode has no other culture. Without this check, the test below could pass in the ordinary mode.
            Assert.Throws<CultureNotFoundException>(() => new CultureInfo("tr-TR"));
        }

        CheckWordsThatDependOnGlobalization();
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task InvariantGlobalizationDoesNotChangeTheWords()
    {
        var start = new ProcessStartInfo("dotnet",
            [typeof(WordCounterTests).Assembly.Location, "--filter-method",
                $"*.{nameof(WordCounterTests)}.{nameof(WordsThatDependOnGlobalization)}"])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment[InvariantVariable] = "1";
        using var child = Process.Start(start)!;
        var errors = child.StandardError.ReadToEndAsync(Token);
        var output = await child.StandardOutput.ReadToEndAsync(Token).ConfigureAwait(true);
        await child.WaitForExitAsync(Token).ConfigureAwait(true);

        // The code is not 0 if the filter finds no test.
        Assert.True(child.ExitCode == 0, $"{output}\n{await errors.ConfigureAwait(true)}");
    }

    [Fact]
    public void BadArgumentsAreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>("minDocuments", () => Transforms.CountWords(0));
        Assert.Equal(1, Transforms.CountWords().MinDocuments);
        Assert.Throws<ArgumentNullException>("documents", () => Transforms.CountWords().Fit(null!));
        var error = Assert.Throws<ArgumentException>("documents", () => Transforms.CountWords().Fit(["a", null!]));
        Assert.Contains("Document 1", error.Message, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>("documents", () => Transforms.CountWords().Fit([]));
        error = Assert.Throws<ArgumentException>("documents", () => Transforms.CountWords().Fit(["", "?!"]));
        Assert.Contains("no words", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("documents", () => Transforms.CountWords(2).Fit(["a", "b"]));
        Assert.Contains("2 documents", error.Message, StringComparison.Ordinal);

        var counter = Transforms.CountWords().Fit(["a"]);
        Assert.Throws<ArgumentNullException>("documents", () => counter.Transform(null!));
        error = Assert.Throws<ArgumentException>("documents", () => counter.Transform(["a", "a", null!]));
        Assert.Contains("Document 2", error.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)counter.Words)[0] = "b");
    }

    private static void CheckWordsThatDependOnGlobalization()
    {
        // .NET combines no accents in invariant mode, and lowercases I to ı in Turkish. The reference has more scripts.
        Assert.Equal(["caf\u00e9", "istanbul", "\u1e96"],
            Transforms.CountWords().Fit(["CAF\u00c9 CAFE\u0301 cafe\u0301", "ISTANBUL istanbul", "H\u0331"]).Words);
        Assert.Equal(Strings("words"), Transforms.CountWords().Fit([.. Strings("documents")]).Words);

        // Another process also has other hash codes for the pairs.
        Assert.Equal(Strings("words_and_pairs"), Transforms.CountWordsAndPairs(2).Fit([.. Strings("documents")]).Words);
    }

    private static IEnumerable<string> Strings(string name) =>
        s_reference.GetProperty(name).EnumerateArray().Select(item => item.GetString()!);

    private static double[] Row(SparseMatrix<double> matrix, int row) =>
        [.. Enumerable.Range(0, matrix.ColumnCount).Select(column => matrix[row, column])];
}
