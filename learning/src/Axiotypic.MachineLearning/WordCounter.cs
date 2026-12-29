// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Learns a list of words from training documents, to give each word a column of counts.</summary>
/// <remarks>
/// A word is a run of letters and decimal digits, with the accents and other marks that follow them, in lower case.
/// Anything else ends a word, so <c>don't</c> gives <c>don</c> and <c>t</c>. This does not suit languages that are
/// written without spaces, such as Chinese and Japanese. The two ways to encode a letter such as <c>é</c> give the same
/// word. The rule depends on neither the current culture nor the globalization mode.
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
    /// <remarks>Stores information per distinct word. Only a text pipeline also needs the counts per document.</remarks>
    /// <param name="documents">The training documents. An empty one is allowed.</param>
    /// <exception cref="ArgumentException">A document is null, or no word occurs in enough documents.</exception>
    public FittedWordCounter Fit(IReadOnlyList<string> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        return Learn(documents, null, CancellationToken.None).Words;
    }

    /// <summary>Learns the words, and counts them in the same pass over the text.</summary>
    internal (FittedWordCounter Words, SparseMatrix<double> Counts) FitAndCount(IReadOnlyList<string> documents,
        CancellationToken cancellationToken)
    {
        var counts = new WordCounts();
        var (words, kept, total) = Learn(documents, counts, cancellationToken);
        var columnOf = new int[total];
        Array.Fill(columnOf, -1);
        for (var column = 0; column < kept.Length; column++)
        {
            columnOf[kept[column]] = column;
        }

        return (words, counts.ToMatrix(kept.Length, columnOf));
    }

    private (FittedWordCounter Words, int[] Kept, int Total) Learn(IReadOnlyList<string> documents, WordCounts? counts,
        CancellationToken cancellationToken)
    {
        // Number the words in the order in which they appear, and sort them once the list is complete.
        var found = new List<string>();
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        var lookup = numbers.GetAlternateLookup<ReadOnlySpan<char>>();
        // For a minimum above one, count each word just once per document even if it occurs many times.
        List<(int LastDocument, int Count)>? frequencies = MinDocuments > 1 ? [] : null;
        var row = 0;
        foreach (var document in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reader = new WordReader(FittedWordCounter.Check(document, row, nameof(documents)));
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
                        frequencies?.Add((-1, 0));
                    }
                }

                if (frequencies is not null && frequencies[number].LastDocument != row)
                {
                    frequencies[number] = (row, frequencies[number].Count + 1);
                }

                counts?.Add(number);
            }

            counts?.EndDocument();
            row++;
        }

        int[] kept = [.. Enumerable.Range(0, found.Count)
            .Where(number => frequencies is null || frequencies[number].Count >= MinDocuments)];
        if (kept.Length == 0)
        {
            throw new ArgumentException(MinDocuments == 1 ? "The documents contain no words."
                : $"No word occurs in {MinDocuments} documents.", nameof(documents));
        }

        string[] words = [.. kept.Select(number => found[number])];
        Array.Sort(words, kept, StringComparer.Ordinal);
        return (new FittedWordCounter(words, CurrentUnicodeVersion), kept, found.Count);
    }
}
