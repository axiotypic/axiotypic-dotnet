// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Counts the words of a fixed list, and any pairs of adjacent words in it, in each document.</summary>
/// <remarks>It does not change, so several threads can use it at once.</remarks>
public sealed class FittedWordCounter
{
    /// <summary>Stands between the words of a pair in <see cref="Words"/>. No word contains it.</summary>
    internal const char PairSeparator = ' ';

    private readonly string[] _words;

    // The columns of single words, and the columns of pairs by the columns of their two words.
    private readonly Dictionary<string, int> _columns;
    private readonly Dictionary<(int First, int Second), int>? _pairs;

    // Takes over the array. The words are different, in order, and in the form that WordReader.Fold gives. A pair is two of
    // the other words with a separator between them.
    internal FittedWordCounter(string[] words, Version unicodeVersion, bool includesPairs = false)
    {
        _words = words;
        UnicodeVersion = unicodeVersion;
        IncludesPairs = includesPairs;
        Words = ImmutableCollectionsMarshal.AsImmutableArray(words);
        var pairCount = includesPairs ? words.Count(word => word.Contains(PairSeparator, StringComparison.Ordinal)) : 0;
        _columns = new Dictionary<string, int>(words.Length - pairCount, StringComparer.Ordinal);
        for (var column = 0; column < words.Length; column++)
        {
            if (!includesPairs || !words[column].Contains(PairSeparator, StringComparison.Ordinal))
            {
                _columns.Add(words[column], column);
            }
        }

        if (!includesPairs)
        {
            return;
        }

        _pairs = new Dictionary<(int, int), int>(pairCount);
        var lookup = _columns.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var column = 0; column < words.Length; column++)
        {
            var separator = words[column].IndexOf(PairSeparator, StringComparison.Ordinal);
            if (separator >= 0)
            {
                _pairs.Add((lookup[words[column].AsSpan(0, separator)], lookup[words[column].AsSpan(separator + 1)]), column);
            }
        }
    }

    /// <summary>The words in column order, sorted by their UTF-16 codes.</summary>
    /// <remarks>A pair is in the list as its two words with one space between them, such as <c>red blue</c>. The words come
    /// from the training documents, so they can include names and other private text.</remarks>
    public IReadOnlyList<string> Words { get; }

    /// <summary>Whether <see cref="Transform"/> also counts pairs of adjacent words.</summary>
    public bool IncludesPairs { get; }

    /// <summary>Version of Unicode whose rules gave these words. A saved file keeps it.</summary>
    /// <remarks>
    /// <see cref="Transform"/> always uses the rules of <see cref="WordCounter.CurrentUnicodeVersion"/>. If that is another
    /// version, a document with a character whose rules differ can give other words than it did in training.
    /// </remarks>
    public Version UnicodeVersion { get; }

    /// <summary>Number of words and pairs, which is the number of columns.</summary>
    public int FeatureCount => _words.Length;

    /// <summary>Counts the words, and any pairs, of each document.</summary>
    /// <remarks>Words and pairs that are not in the list are left out. A left-out word still stands between its neighbors, so
    /// they form no pair. A document without any word of the list gives a row of zeros.</remarks>
    /// <returns>A matrix with one row for each document and one column for each word or pair.</returns>
    /// <param name="documents">Documents in input order. Words outside the fitted vocabulary contribute no
    /// counts.</param>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public SparseMatrix<double> Transform(IReadOnlyList<string> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var lookup = _columns.GetAlternateLookup<ReadOnlySpan<char>>();
        var counts = new WordCounts();
        foreach (var document in documents)
        {
            var reader = new WordReader(Check(document, counts.DocumentCount, nameof(documents)));
            var previous = -1;
            while (reader.TryRead(out var word))
            {
                if (!lookup.TryGetValue(word, out var column) && !_columns.TryGetValue(WordReader.Fold(word), out column))
                {
                    previous = -1;
                    continue;
                }

                counts.Add(column);
                if (_pairs is not null)
                {
                    if (previous >= 0 && _pairs.TryGetValue((previous, column), out var pair))
                    {
                        counts.Add(pair);
                    }

                    previous = column;
                }
            }

            counts.EndDocument();
        }

        return counts.ToMatrix(FeatureCount);
    }

    internal static string Check(string? document, int position, string parameterName) => document
        ?? throw new ArgumentException($"Document {position} is null.", parameterName);
}
