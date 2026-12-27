// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Learns a list of words from training documents, to give each word a column of counts.</summary>
/// <remarks>
/// A word is a run of letters, the accents and other marks that follow them, and decimal digits, in lower case. Anything
/// else ends a word, so <c>don't</c> gives <c>don</c> and <c>t</c>. This does not suit languages that are written without
/// spaces, such as Chinese and Japanese. The two ways to encode a letter such as <c>é</c> give the same word. The rule
/// depends on neither the current culture nor the globalization mode.
/// </remarks>
public sealed class WordCounter
{
    internal WordCounter(int minDocuments)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minDocuments);
        MinDocuments = minDocuments;
    }

    /// <summary>Version of Unicode whose rules this program uses to find the words of a document.</summary>
    /// <remarks>It comes from the package <c>Meziantou.Framework.Unicode</c>. Compare it with
    /// <see cref="FittedWordCounter.UnicodeVersion"/> after you load a saved list.</remarks>
    public static Version CurrentUnicodeVersion => WordReader.UnicodeVersion;

    /// <summary>Smallest number of training documents that must contain a word to keep it.</summary>
    public int MinDocuments { get; }

    /// <summary>Learns the words of the training documents.</summary>
    /// <param name="documents">The training documents. An empty one is allowed.</param>
    /// <exception cref="ArgumentException">A document is null, or no word occurs in enough documents.</exception>
    public FittedWordCounter Fit(IReadOnlyList<string> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        return FitAndCount(documents, CancellationToken.None).Words;
    }

    /// <summary>Learns the words, and counts them in the same pass over the text.</summary>
    internal (FittedWordCounter Words, SparseMatrix<double> Counts) FitAndCount(IReadOnlyList<string> documents,
        CancellationToken cancellationToken)
    {
        // Number the words in the order in which they appear, and sort them once the list is complete.
        var found = new List<string>();
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        var lookup = numbers.GetAlternateLookup<ReadOnlySpan<char>>();
        var counts = new WordCounts();
        foreach (var document in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reader = new WordReader(FittedWordCounter.Check(document, counts.DocumentCount, nameof(documents)));
            while (reader.TryRead(out var word))
            {
                // A word that is in the list needs no folding, because folding it again changes nothing.
                if (!lookup.TryGetValue(word, out var number))
                {
                    var folded = WordReader.Fold(word);
                    if (!numbers.TryGetValue(folded, out number))
                    {
                        number = found.Count;
                        numbers.Add(folded, number);
                        found.Add(folded);
                    }
                }

                counts.Add(number);
            }

            counts.EndDocument();
        }

        var documentsWith = counts.DocumentsWithEachWord();
        int[] kept = [.. Enumerable.Range(0, found.Count).Where(number => documentsWith[number] >= MinDocuments)];
        if (kept.Length == 0)
        {
            throw new ArgumentException(MinDocuments == 1 ? "The documents contain no words."
                : $"No word occurs in {MinDocuments} documents.", nameof(documents));
        }

        string[] words = [.. kept.Select(number => found[number])];
        Array.Sort(words, kept, StringComparer.Ordinal);
        var columnOf = new int[found.Count];
        Array.Fill(columnOf, -1);
        for (var column = 0; column < kept.Length; column++)
        {
            columnOf[kept[column]] = column;
        }

        return (new FittedWordCounter(words, CurrentUnicodeVersion), counts.ToMatrix(kept.Length, columnOf));
    }
}

/// <summary>Counts the words of a fixed list in each document.</summary>
/// <remarks>It does not change, so several threads can use it at once.</remarks>
public sealed class FittedWordCounter
{
    private readonly string[] _words;
    private readonly Dictionary<string, int> _columns;

    // Takes over the array. The words are different, in order, and in the form that WordReader.Fold gives.
    internal FittedWordCounter(string[] words, Version unicodeVersion)
    {
        _words = words;
        UnicodeVersion = unicodeVersion;
        Words = Array.AsReadOnly(words);
        _columns = new Dictionary<string, int>(words.Length, StringComparer.Ordinal);
        for (var column = 0; column < words.Length; column++)
        {
            _columns.Add(words[column], column);
        }
    }

    /// <summary>The words in column order, sorted by their UTF-16 codes.</summary>
    /// <remarks>They come from the training documents, so they can include names and other private text.</remarks>
    public IReadOnlyList<string> Words { get; }

    /// <summary>Version of Unicode whose rules gave these words. A saved file keeps it.</summary>
    /// <remarks>
    /// <see cref="Transform"/> always uses the rules of <see cref="WordCounter.CurrentUnicodeVersion"/>. If that is another
    /// version, a document with a character whose rules differ can give other words than it did in training.
    /// </remarks>
    public Version UnicodeVersion { get; }

    /// <summary>Number of words, which is the number of columns.</summary>
    public int FeatureCount => _words.Length;

    /// <summary>Counts the words of each document.</summary>
    /// <remarks>Words that are not in the list are left out. A document without any word of the list gives a row of
    /// zeros.</remarks>
    /// <returns>A matrix with one row for each document and one column for each word.</returns>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public SparseMatrix<double> Transform(IReadOnlyList<string> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var lookup = _columns.GetAlternateLookup<ReadOnlySpan<char>>();
        var counts = new WordCounts();
        foreach (var document in documents)
        {
            var reader = new WordReader(Check(document, counts.DocumentCount, nameof(documents)));
            while (reader.TryRead(out var word))
            {
                if (lookup.TryGetValue(word, out var column) || _columns.TryGetValue(WordReader.Fold(word), out column))
                {
                    counts.Add(column);
                }
            }

            counts.EndDocument();
        }

        return counts.ToMatrix(FeatureCount);
    }

    internal static string Check(string? document, int position, string parameterName) => document
        ?? throw new ArgumentException($"Document {position} is null.", parameterName);
}
