// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Counts of each combination of an actual and a predicted class.</summary>
/// <remarks>
/// Actual classes are on the rows and predicted classes on the columns, both in the declared order. Every declared class
/// has a row and a column, even if no observation has it. Counts include every observation. The accuracy uses the weights,
/// which default to one per observation, so an observation of weight zero affects only the counts. The table keeps no input
/// arrays.
/// </remarks>
public sealed class MulticlassConfusionMatrix
{
    private readonly int[] _counts;
    private readonly double[] _weights;

    // The codes are checked columns of the classes. An empty span of weights counts each observation once.
    internal MulticlassConfusionMatrix(ClassLabels classes, ReadOnlySpan<int> actual, ReadOnlySpan<int> predicted,
        ReadOnlySpan<double> weights)
    {
        Classes = classes;
        RowCount = actual.Length;
        var cells = new ConfusionMatrix.Cell[checked(classes.Count * classes.Count)];
        for (var row = 0; row < actual.Length; row++)
        {
            cells[actual[row] * classes.Count + predicted[row]].Add(weights.IsEmpty ? 1 : weights[row]);
        }

        _counts = new int[cells.Length];
        _weights = new double[cells.Length];
        var correct = default(ExactProductSum);
        var total = default(ExactProductSum);
        for (var i = 0; i < cells.Length; i++)
        {
            if (cells[i].Count == 0)
            {
                continue;
            }

            var weight = cells[i].Weight;
            _counts[i] = cells[i].Count;
            _weights[i] = weight.GetSum();
            total.Add(weight);

            // The diagonal holds the entries at 0, K + 1, 2 (K + 1) and so on.
            if (i % (classes.Count + 1) == 0)
            {
                correct.Add(weight);
            }
        }

        TotalWeight = total.GetSum();
        Accuracy = total.Sign == 0 ? double.NaN : correct.GetSum(total);
    }

    /// <summary>Gets the classes on both axes, in the declared order.</summary>
    public ClassLabels Classes { get; }

    /// <summary>Gets the number of observations, including those with zero weight.</summary>
    public int RowCount { get; }

    /// <summary>Gets the sum of the weights of all observations, or positive infinity if it is too large for a
    /// double.</summary>
    public double TotalWeight { get; }

    /// <summary>Gets the share of the total weight on correct predictions, or NaN if no observation has weight.</summary>
    /// <remarks>It comes from the unrounded sums of the weights.</remarks>
    public double Accuracy { get; }

    /// <summary>Gets the number of observations in each cell, with shape [actual class, predicted class].</summary>
    /// <remarks>The view borrows storage from this object and does not allow writes.</remarks>
    public ReadOnlyTensorSpan<int> Counts => new(_counts, [Classes.Count, Classes.Count]);

    /// <summary>Gets the sum of the weights in each cell, with shape [actual class, predicted class].</summary>
    /// <remarks>A sum too large for a double is positive infinity. The view borrows storage from this object and does not
    /// allow writes.</remarks>
    public ReadOnlyTensorSpan<double> Weights => new(_weights, [Classes.Count, Classes.Count]);

    /// <summary>Returns the number of observations of one class that were predicted as the same or another class.</summary>
    /// <param name="actual">The class that occurred.</param>
    /// <param name="predicted">The class that was predicted.</param>
    /// <exception cref="ArgumentException">A label was not declared.</exception>
    public int GetCount(string actual, string predicted) => _counts[IndexOf(actual, predicted)];

    /// <summary>Returns the weight of the observations of one class that were predicted as the same or another
    /// class.</summary>
    /// <param name="actual">The class that occurred.</param>
    /// <param name="predicted">The class that was predicted.</param>
    /// <exception cref="ArgumentException">A label was not declared.</exception>
    public double GetWeight(string actual, string predicted) => _weights[IndexOf(actual, predicted)];

    private int IndexOf(string actual, string predicted)
    {
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(predicted);
        return Find(actual, nameof(actual)) * Classes.Count + Find(predicted, nameof(predicted));

        int Find(string label, string parameter) => Classes.IndexOf(label) is var column and >= 0
            ? column : throw new ArgumentException($"The class '{label}' was not declared.", parameter);
    }
}
