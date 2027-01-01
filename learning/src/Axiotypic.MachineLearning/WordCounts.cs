// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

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

    /// <summary>Consumes the counts and returns a matrix with one row for each document.</summary>
    /// <param name="columnCount">The number of columns.</param>
    /// <param name="columnOf">The column of each word, or -1 to leave it out. If null, the number of a word is its
    /// column.</param>
    public SparseMatrix<double> Finish(int columnCount, int[]? columnOf = null)
    {
        // FromCompressedRows copies its inputs. Compact and sort in place before that copy. No list grows from here on.
        var offsets = CollectionsMarshal.AsSpan(_offsets);
        var columns = CollectionsMarshal.AsSpan(_words);
        var counts = CollectionsMarshal.AsSpan(_counts);
        var next = 0;
        for (var row = 0; row < DocumentCount; row++)
        {
            var first = offsets[row];
            offsets[row] = next;
            if (columnOf is null)
            {
                next = offsets[row + 1];
            }
            else
            {
                // A word contributes at most one entry, so next never passes the entry we are reading.
                for (var k = first; k < offsets[row + 1]; k++)
                {
                    var column = columnOf[columns[k]];
                    if (column >= 0)
                    {
                        columns[next] = column;
                        counts[next++] = counts[k];
                    }
                }
            }

            var entries = offsets[row]..next;
            columns[entries].Sort(counts[entries]);
        }

        offsets[^1] = next;
        return SparseMatrix.FromCompressedRows<double>(DocumentCount, columnCount, offsets, columns[..next], counts[..next]);
    }
}
