// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Learns a weight for each word from the training documents. A word in fewer of them gets a larger weight.</summary>
/// <remarks>
/// <para>
/// This is a form of TF-IDF, short for term frequency and inverse document frequency. The weight of a word is
/// ln((1 + n) / (1 + d)) + 1, where n is the number of training documents, including empty ones, and d is the number of
/// them that contain the word. A word in every document has weight 1.
/// </para>
/// <para>
/// For a word that occurs k times in a document, the new value is (1 + ln k) times the weight. The row is then divided by
/// the square root of the sum of its squares. So it has length 1, however long the document is. A row of zeros stays as
/// it is. The values equal those of <c>TfidfTransformer(sublinear_tf=True)</c> in scikit-learn.
/// </para>
/// </remarks>
public sealed class WordWeighter
{
    internal WordWeighter()
    {
    }

    /// <summary>Learns the weights from the counts of the training documents.</summary>
    /// <param name="counts">A nonempty matrix with one row per document and one column per word, as
    /// <see cref="FittedWordCounter.Transform"/> returns it.</param>
    /// <returns>The weights to reuse on new documents.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, or a value is not a whole number of zero or
    /// more.</exception>
    public FittedWordWeighter Fit(SparseMatrix<double> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        if (counts.RowCount == 0 || counts.ColumnCount == 0)
        {
            throw new ArgumentException("Training requires at least one document and one word.", nameof(counts));
        }

        FittedWordWeighter.CheckCounts(counts);
        return FitValidated(counts);
    }

    // The same configuration object is usable on its own and as a step in a pipeline.
#pragma warning disable CA1822
    internal FittedWordWeighter FitValidated(SparseMatrix<double> counts)
#pragma warning restore CA1822
    {
        // The matrix can store a zero, which is not an occurrence.
        var documents = new int[counts.ColumnCount];
        var values = counts.Values;
        var columns = counts.ColumnIndices;
        for (var k = 0; k < values.Length; k++)
        {
            if (values[k] > 0)
            {
                documents[columns[k]]++;
            }
        }

        var weights = new double[documents.Length];
        for (var column = 0; column < weights.Length; column++)
        {
            weights[column] = WeightOf(counts.RowCount, documents[column]);
        }

        return new FittedWordWeighter(weights);
    }

    /// <summary>Gets the weight of a word from the number of training documents and the number that contain it.</summary>
    internal static double WeightOf(int documents, int withWord) => Math.Log((1.0 + documents) / (1.0 + withWord)) + 1;
}
