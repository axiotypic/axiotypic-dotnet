// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>Counts of each combination of an actual and a predicted class.</summary>
/// <remarks>
/// Each declared class has a row for the actual class and a column for the predicted one, in the order of
/// <see cref="Classes"/>. A class that does not occur has a row of zeros, but the model can still predict it. Counts
/// include every row of data. Weights default to one per row, so a row of weight zero affects only the counts. A sum of
/// weights too large for a double gives positive infinity, but the accuracy uses the unrounded sums. The table keeps no
/// input arrays. When the number of possible class pairs is large compared with the number of observations, the table
/// stores only the pairs that occur.
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.MachineLearning;
///
/// var risk = new ClassLabels("low", "medium", "high");
/// string[] actual = ["low", "low", "medium", "medium"];
/// string[] predicted = ["low", "medium", "medium", "high"];
/// var table = Metrics.MulticlassDecisionsFromLabels(actual, predicted, risk);
/// int tooHigh = table.GetCount(actual: "medium", predicted: "high"); // 1
/// double accuracy = table.Accuracy;                                   // 0.5
/// </code>
/// <code language="fsharp">
/// open Axiotypic.MachineLearning
///
/// let risk = ClassLabels("low", "medium", "high")
/// let actual = [| "low"; "low"; "medium"; "medium" |]
/// let predicted = [| "low"; "medium"; "medium"; "high" |]
/// let table = Metrics.MulticlassDecisionsFromLabels(actual, predicted, risk)
/// let tooHigh = table.GetCount(actual = "medium", predicted = "high") // 1
/// let accuracy = table.Accuracy                                       // 0.5
/// </code>
/// </example>
public sealed class MulticlassConfusionMatrix
{
    private readonly Dictionary<(int Actual, int Predicted), ConfusionMatrix.Cell>? _sparse;
    private readonly int[] _counts = [];
    private readonly double[]? _weights;

    // The caller has checked the positions and the weights, if any.
    internal MulticlassConfusionMatrix(ClassLabels classes, ReadOnlySpan<int> actual, ReadOnlySpan<int> predicted,
        ReadOnlySpan<double> weights)
    {
        Classes = classes;
        RowCount = actual.Length;
        var size = (long)classes.Count * classes.Count;
        // A dictionary entry costs several times as much as a count. Keep small tables dense and bound
        // the number of empty cells even when a caller declares many more classes than occur in the data.
        if (size > Array.MaxLength || size > Math.Max(64, 8L * RowCount))
        {
            _sparse = [];
            for (var row = 0; row < actual.Length; row++)
            {
                var pair = (actual[row], predicted[row]);
                CollectionsMarshal.GetValueRefOrAddDefault(_sparse, pair, out _).Add(weights.IsEmpty ? 1 : weights[row]);
            }
        }
        else
        {
            _counts = new int[(int)size];
            var cells = weights.IsEmpty ? null : new ConfusionMatrix.Cell[_counts.Length];
            for (var row = 0; row < actual.Length; row++)
            {
                var position = (actual[row] * classes.Count) + predicted[row];
                _counts[position]++;
                cells?[position].Add(weights[row]);
            }

            if (cells is not null)
            {
                _weights = Array.ConvertAll(cells, cell => cell.Weight.GetSum());
            }
        }

        var (correct, total) = Metrics.CorrectWeight(actual, predicted, weights);
        TotalWeight = total.GetSum();
        Accuracy = total.Sign == 0 ? double.NaN : correct.GetSum(total);
    }

    /// <summary>Gets the classes in the order of the rows and of the columns.</summary>
    public ClassLabels Classes { get; }

    /// <summary>Gets the number of rows of data, including those with zero weight.</summary>
    public int RowCount { get; }

    /// <summary>Gets the sum of the weights of all rows of data.</summary>
    public double TotalWeight { get; }

    /// <summary>Gets the share of the weight whose predicted class is the actual one, or NaN if all weights are
    /// zero.</summary>
    public double Accuracy { get; }

    /// <summary>Returns the number of rows of data with this combination of classes.</summary>
    /// <param name="actual">The label of the class that occurred.</param>
    /// <param name="predicted">The label of the class that was predicted.</param>
    /// <exception cref="ArgumentException">A label is not one of the declared classes.</exception>
    public int GetCount(string actual, string predicted)
    {
        var pair = Position(actual, predicted);
        return _sparse is null ? _counts[(pair.Actual * Classes.Count) + pair.Predicted]
            : _sparse.GetValueOrDefault(pair).Count;
    }

    /// <summary>Returns the sum of the weights of the rows of data with this combination of classes.</summary>
    /// <param name="actual">The label of the class that occurred.</param>
    /// <param name="predicted">The label of the class that was predicted.</param>
    /// <exception cref="ArgumentException">A label is not one of the declared classes.</exception>
    public double GetWeight(string actual, string predicted)
    {
        var pair = Position(actual, predicted);
        if (_sparse is not null)
        {
            return _sparse.GetValueOrDefault(pair).Weight.GetSum();
        }

        var position = (pair.Actual * Classes.Count) + pair.Predicted;
        return _weights is null ? _counts[position] : _weights[position];
    }

    private (int Actual, int Predicted) Position(string actual, string predicted) =>
        (Classes.Find(actual, nameof(actual)), Classes.Find(predicted, nameof(predicted)));
}
