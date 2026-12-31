// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Learns a list of words from training documents, to give each word a column of counts. It can also learn pairs
/// of adjacent words.</summary>
/// <remarks>
/// <para>
/// A word is a run of letters and decimal digits, with the accents and other marks that follow them, in lower case.
/// Anything else ends a word, so <c>don't</c> gives <c>don</c> and <c>t</c>. This does not suit languages that are
/// written without spaces, such as Chinese and Japanese. The two ways to encode a letter such as <c>é</c> give the same
/// word. The rule depends on neither the current culture nor the globalization mode.
/// </para>
/// <para>
/// A pair is two words in a row of one document, whatever separates them. So <c>red. Blue</c> contains the pair
/// <c>red blue</c>. The words of a pair keep their order, and no pair joins two documents.
/// </para>
/// </remarks>
public sealed class WordCounter
{
    internal WordCounter(int minDocuments, bool includesPairs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minDocuments);
        MinDocuments = minDocuments;
        IncludesPairs = includesPairs;
    }

    /// <summary>Version of Unicode whose rules this program uses to find the words of a document.</summary>
    /// <remarks>It comes from the package <c>Meziantou.Framework.Unicode</c>. Compare it with
    /// <see cref="FittedWordCounter.UnicodeVersion"/> after you load a saved list.</remarks>
    public static Version CurrentUnicodeVersion => WordReader.UnicodeVersion;

    /// <summary>Smallest number of training documents that must contain a word or a pair to keep it.</summary>
    public int MinDocuments { get; }

    /// <summary>Whether pairs of adjacent words get columns too.</summary>
    public bool IncludesPairs { get; }

    /// <summary>Learns the words, and any pairs, of the training documents.</summary>
    /// <remarks>Stores information per distinct word and pair. Only a text pipeline also needs the counts per
    /// document.</remarks>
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
        // Number the words and pairs in the order in which they appear, and sort them once the list is complete. A pair has
        // no text until then, because most pairs are too rare to keep.
        var found = new List<string?>();
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        var lookup = numbers.GetAlternateLookup<ReadOnlySpan<char>>();
        // The words of a pair have numbers. The hash code of a tuple has a random seed, so no text can force collisions.
        Dictionary<(int First, int Second), int>? pairs = IncludesPairs ? [] : null;
        // For a minimum above one, count each word just once per document even if it occurs many times.
        List<(int LastDocument, int Count)>? frequencies = MinDocuments > 1 ? [] : null;
        var row = 0;
        foreach (var document in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reader = new WordReader(FittedWordCounter.Check(document, row, nameof(documents)));
            var previous = -1;
            while (reader.TryRead(out var word))
            {
                // A word that is in the list needs no folding, because folding it again changes nothing.
                if (!lookup.TryGetValue(word, out var number))
                {
                    var folded = WordReader.Fold(word);
                    if (!numbers.TryGetValue(folded, out number))
                    {
                        number = Next(folded);
                        numbers.Add(folded, number);
                    }
                }

                Count(number);
                if (pairs is not null)
                {
                    if (previous >= 0)
                    {
                        if (!pairs.TryGetValue((previous, number), out var pair))
                        {
                            pair = Next(null);
                            pairs.Add((previous, number), pair);
                        }

                        Count(pair);
                    }

                    previous = number;
                }
            }

            counts?.EndDocument();
            row++;
        }

        // A document with a pair has both of its words, so the list has the words of every pair that it keeps.
        int[] kept = [.. Enumerable.Range(0, found.Count).Where(IsKept)];
        if (kept.Length == 0)
        {
            throw new ArgumentException(MinDocuments == 1 ? "The documents contain no words."
                : $"No word occurs in {MinDocuments} documents.", nameof(documents));
        }

        foreach (var ((first, second), number) in pairs ?? [])
        {
            if (IsKept(number))
            {
                found[number] = $"{found[first]}{FittedWordCounter.PairSeparator}{found[second]}";
            }
        }

        string[] words = [.. kept.Select(number => found[number]!)];
        Array.Sort(words, kept, StringComparer.Ordinal);
        return (new FittedWordCounter(words, CurrentUnicodeVersion, IncludesPairs), kept, found.Count);

        int Next(string? word)
        {
            found.Add(word);
            frequencies?.Add((-1, 0));
            return found.Count - 1;
        }

        void Count(int number)
        {
            if (frequencies is not null && frequencies[number].LastDocument != row)
            {
                frequencies[number] = (row, frequencies[number].Count + 1);
            }

            counts?.Add(number);
        }

        bool IsKept(int number) => frequencies is null || frequencies[number].Count >= MinDocuments;
    }
}
