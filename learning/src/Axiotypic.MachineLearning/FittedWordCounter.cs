// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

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
        Words = ImmutableCollectionsMarshal.AsImmutableArray(words);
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
