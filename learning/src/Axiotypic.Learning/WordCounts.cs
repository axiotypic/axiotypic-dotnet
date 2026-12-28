// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Learning;

/// <summary>Collects the counts of numbered words, one document after another.</summary>
internal sealed class WordCounts
{
    private readonly List<int> _offsets = [0];
    private readonly List<int> _words = [];
    private readonly List<double> _counts = [];

    // The last entry of each word. It belongs to the current document if it comes after the end of the previous one.
    private readonly List<int> _last = [];

    /// <summary>The number of documents that are complete.</summary>
    public int DocumentCount => _offsets.Count - 1;

    /// <summary>Counts one more use of a word in the current document.</summary>
    public void Add(int word)
    {
        while (_last.Count <= word)
        {
            _last.Add(-1);
        }

        if (_last[word] >= _offsets[^1])
        {
            _counts[_last[word]]++;
            return;
        }

        _last[word] = _words.Count;
        _words.Add(word);
        _counts.Add(1);
    }

    public void EndDocument() => _offsets.Add(_words.Count);

    /// <summary>Gets the number of documents that contain each word.</summary>
    public int[] DocumentsWithEachWord()
    {
        var documents = new int[_last.Count];
        foreach (var word in _words)
        {
            documents[word]++;
        }

        return documents;
    }

    /// <summary>Makes a matrix with one row for each document.</summary>
    /// <param name="columnCount">The number of columns.</param>
    /// <param name="columnOf">The column of each word, or -1 to leave it out. If null, the number of a word is its
    /// column.</param>
    public SparseMatrix<double> ToMatrix(int columnCount, int[]? columnOf = null)
    {
        var offsets = new int[_offsets.Count];
        var columns = new int[_words.Count];
        var counts = new double[_words.Count];
        var next = 0;
        for (var row = 0; row < DocumentCount; row++)
        {
            for (var k = _offsets[row]; k < _offsets[row + 1]; k++)
            {
                var column = columnOf is null ? _words[k] : columnOf[_words[k]];
                if (column >= 0)
                {
                    columns[next] = column;
                    counts[next++] = _counts[k];
                }
            }

            columns.AsSpan(offsets[row]..next).Sort(counts.AsSpan(offsets[row]..next));
            offsets[row + 1] = next;
        }

        return SparseMatrix.FromCompressedRows<double>(DocumentCount, columnCount, offsets, columns.AsSpan(0, next),
            counts.AsSpan(0, next));
    }
}
