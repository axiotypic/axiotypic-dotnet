// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

public static partial class Metrics
{
    // Rounding each probability to single precision moves the sum of a row by at most 6e-8, however many classes it
    // has. The rest leaves room for the division that made them add up to 1.
    private const double LeastSum = 0.999999;
    private const double GreatestSum = 1.000001;

    /// <summary>Returns the log loss with several classes: the mean of −ln(p), where p is the probability that the
    /// model gave to the class that occurred.</summary>
    /// <remarks>The loss uses each probability as it is. The order of the classes does not change it. With two classes
    /// it is the same as <see cref="LogLoss(ReadOnlySpan{double}, ReadOnlySpan{double})"/>, apart from
    /// rounding.</remarks>
    /// <param name="labels">The class that occurred in each row.</param>
    /// <param name="probabilities">One row per label and one column per declared class. Each probability must be from 0
    /// to 1, and each row must add up to 1 within 0.000001.</param>
    /// <param name="classes">The classes in the order of the columns.</param>
    /// <returns>The mean loss, which is 0 for a perfect prediction. It is infinite if the model gave the probability 0
    /// to a class that occurred. The probabilities are never moved away from 0 to avoid that.</returns>
    /// <exception cref="ArgumentException">There are no rows, the shapes do not match, a label is not one of the
    /// declared classes, or a row of probabilities is not valid.</exception>
    /// <example>
    /// The model gave the probabilities 1/2 and 1/4 to the classes that occurred. The mean of ln(2) and ln(4) is 1.04.
    /// <code>
    /// using Axiotypic.MachineLearning;
    /// using System.Numerics.Tensors;
    ///
    /// var classes = new ClassLabels("A", "B", "C");
    /// var probabilities = Tensor.Create(new double[] { 0.5, 0.25, 0.25, 0.5, 0.25, 0.25 }, [2, 3]);
    /// double loss = Metrics.MulticlassLogLoss(["A", "C"], probabilities, classes); // 1.04
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.MachineLearning
    ///
    /// let classes = ClassLabels("A", "B", "C")
    /// let observed = [| "A"; "C" |]
    /// let values = [| 0.5; 0.25; 0.25; 0.5; 0.25; 0.25 |]
    /// let probabilities = Tensor.Create(values, ReadOnlySpan&lt;nativeint&gt;([| 2n; 3n |]))
    /// let loss = Metrics.MulticlassLogLoss(observed, probabilities, classes) // 1.04
    /// </code>
    /// </example>
    public static double MulticlassLogLoss(ReadOnlySpan<string> labels, Tensor<double> probabilities,
        ClassLabels classes)
        => ClassLogLoss(EncodeLabels(labels, classes), ReadProbabilities(probabilities, labels.Length, classes),
            classes.Count, []);

    /// <summary>Returns the weighted log loss with several classes: the weighted mean of −ln(p), where p is the
    /// probability that the model gave to the class that occurred.</summary>
    /// <param name="labels">The class that occurred in each row.</param>
    /// <param name="probabilities">One row per label and one column per declared class. Each probability must be from 0
    /// to 1, and each row must add up to 1 within 0.000001.</param>
    /// <param name="classes">The classes in the order of the columns.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>The mean loss. It is infinite if the model gave the probability 0 to the class that occurred in a row
    /// with a weight above 0.</returns>
    /// <exception cref="ArgumentException">There are no rows, the shapes do not match, a label is not one of the
    /// declared classes, a row of probabilities is not valid, or the weights are not valid. Rows with weight 0 must be
    /// valid too.</exception>
    public static double MulticlassLogLoss(ReadOnlySpan<string> labels, Tensor<double> probabilities,
        ClassLabels classes, ReadOnlySpan<double> weights)
    {
        var observed = EncodeLabels(labels, classes);
        var values = ReadProbabilities(probabilities, labels.Length, classes);
        RowWeights.Check(weights, labels.Length);
        return ClassLogLoss(observed, values, classes.Count, weights);
    }

    /// <summary>Counts each combination of an actual and a predicted class.</summary>
    /// <param name="labels">The class that occurred in each row.</param>
    /// <param name="predictedLabels">The predicted class of each row.</param>
    /// <param name="classes">The classes in the order to use for the table.</param>
    /// <returns>A table with the actual classes in its rows and the predicted classes in its columns.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, or a label is not one of the declared
    /// classes.</exception>
    public static MulticlassConfusionMatrix MulticlassDecisionsFromLabels(ReadOnlySpan<string> labels,
        ReadOnlySpan<string> predictedLabels, ClassLabels classes)
        => new(classes, EncodeLabels(labels, classes), EncodePredictions(predictedLabels, labels.Length, classes), []);

    /// <summary>Counts each combination of an actual and a predicted class and sums the row weights for each.</summary>
    /// <param name="labels">The class that occurred in each row.</param>
    /// <param name="predictedLabels">The predicted class of each row.</param>
    /// <param name="classes">The classes in the order to use for the table.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>A table with the actual classes in its rows and the predicted classes in its columns.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label is not one of the declared
    /// classes, or the weights are not valid. Rows with weight 0 must be valid too.</exception>
    public static MulticlassConfusionMatrix MulticlassDecisionsFromLabels(ReadOnlySpan<string> labels,
        ReadOnlySpan<string> predictedLabels, ClassLabels classes, ReadOnlySpan<double> weights)
    {
        var observed = EncodeLabels(labels, classes);
        var predicted = EncodePredictions(predictedLabels, labels.Length, classes);
        RowWeights.Check(weights, labels.Length);
        return new(classes, observed, predicted, weights);
    }

    /// <summary>Predicts the most probable class of each row, then counts each combination of an actual and a predicted
    /// class.</summary>
    /// <remarks>If several classes share the largest probability exactly, the one declared first is the
    /// prediction.</remarks>
    /// <param name="labels">The class that occurred in each row.</param>
    /// <param name="probabilities">One row per label and one column per declared class. Each probability must be from 0
    /// to 1, and each row must add up to 1 within 0.000001.</param>
    /// <param name="classes">The classes in the order of the columns.</param>
    /// <returns>A table with the actual classes in its rows and the predicted classes in its columns.</returns>
    /// <exception cref="ArgumentException">There are no rows, the shapes do not match, a label is not one of the
    /// declared classes, or a row of probabilities is not valid.</exception>
    public static MulticlassConfusionMatrix MulticlassDecisionsFromProbabilities(ReadOnlySpan<string> labels,
        Tensor<double> probabilities, ClassLabels classes)
    {
        var observed = EncodeLabels(labels, classes);
        var predicted = Decide(ReadProbabilities(probabilities, labels.Length, classes), classes.Count);
        return new(classes, observed, predicted, []);
    }

    /// <summary>Predicts the most probable class of each row, then counts each combination of an actual and a predicted
    /// class and sums the row weights for each.</summary>
    /// <remarks>If several classes share the largest probability exactly, the one declared first is the
    /// prediction.</remarks>
    /// <param name="labels">The class that occurred in each row.</param>
    /// <param name="probabilities">One row per label and one column per declared class. Each probability must be from 0
    /// to 1, and each row must add up to 1 within 0.000001.</param>
    /// <param name="classes">The classes in the order of the columns.</param>
    /// <param name="weights">One finite weight of 0 or more for each row, with at least one above 0.</param>
    /// <returns>A table with the actual classes in its rows and the predicted classes in its columns.</returns>
    /// <exception cref="ArgumentException">There are no rows, the shapes do not match, a label is not one of the
    /// declared classes, a row of probabilities is not valid, or the weights are not valid. Rows with weight 0 must be
    /// valid too.</exception>
    public static MulticlassConfusionMatrix MulticlassDecisionsFromProbabilities(ReadOnlySpan<string> labels,
        Tensor<double> probabilities, ClassLabels classes, ReadOnlySpan<double> weights)
    {
        var observed = EncodeLabels(labels, classes);
        var predicted = Decide(ReadProbabilities(probabilities, labels.Length, classes), classes.Count);
        RowWeights.Check(weights, labels.Length);
        return new(classes, observed, predicted, weights);
    }

    // Validation scores the same rows with several measures. It checks the probabilities once, before all of them.
    internal static double ClassLogLoss(ReadOnlySpan<int> observed, ReadOnlySpan<double> probabilities, int classes,
        ReadOnlySpan<double> weights)
    {
        var rows = weights.IsEmpty ? null : RowWeights.FindPositive(weights);
        var losses = new double[rows?.Length ?? observed.Length];
        for (var i = 0; i < losses.Length; i++)
        {
            var row = rows?[i] ?? i;
            var probability = probabilities[(row * classes) + observed[row]];
            if (probability == 0)
            {
                return double.PositiveInfinity;
            }

            // Subtracting from 0 gives a perfect prediction a loss of 0 and not −0.
            losses[i] = 0 - Math.Log(probability);
        }

        if (rows is not null)
        {
            weights = RowWeights.Select(weights, rows);
        }

        if (weights.ContainsAnyExcept(1))
        {
            return WeightedMoments.Mean(losses, weights).Mean;
        }

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var loss in losses)
        {
            sum.Add(loss);
        }

        return sum.GetSum() / losses.Length;
    }

    internal static double ClassAccuracy(ReadOnlySpan<int> observed, ReadOnlySpan<double> probabilities, int classes,
        ReadOnlySpan<double> weights)
    {
        var (correct, total) = CorrectWeight(observed, Decide(probabilities, classes), weights);
        return correct.GetSum(total);
    }

    // The exact weight of the rows whose predicted class is the actual one, and of all rows.
    internal static (ExactProductSum Correct, ExactProductSum Total) CorrectWeight(ReadOnlySpan<int> actual,
        ReadOnlySpan<int> predicted, ReadOnlySpan<double> weights)
    {
        var correct = new ConfusionMatrix.Cell();
        var wrong = new ConfusionMatrix.Cell();
        for (var row = 0; row < actual.Length; row++)
        {
            (actual[row] == predicted[row] ? ref correct : ref wrong).Add(weights.IsEmpty ? 1 : weights[row]);
        }

        var total = correct.Weight;
        total.Add(wrong.Weight);
        return (correct.Weight, total);
    }

    internal static int[] Decide(ReadOnlySpan<double> probabilities, int classes)
    {
        var predicted = new int[probabilities.Length / classes];
        for (var row = 0; row < predicted.Length; row++)
        {
            predicted[row] = ClassLabels.Decide(probabilities.Slice(row * classes, classes));
        }

        return predicted;
    }

    // Says what is wrong with the first row that is not a set of probabilities, or returns null if each row is.
    internal static string? FindInvalidRow(ReadOnlySpan<double> probabilities, int classes)
    {
        for (var start = 0; start < probabilities.Length; start += classes)
        {
            var sum = 0.0;
            foreach (var probability in probabilities.Slice(start, classes))
            {
                // The comparison is false for NaN.
                if (!(probability is >= 0 and <= 1))
                {
                    return $"Each probability at row {start / classes} must be between 0 and 1.";
                }

                sum += probability;
            }

            // Adding the values in turn rounds differently for each order of the classes. The exact sum does not, so it
            // decides every row that is not well inside the limits.
            if (Math.Abs(sum - 1) > (GreatestSum - LeastSum) / 4)
            {
                sum = ExactDotProduct.Sum(probabilities.Slice(start, classes), CancellationToken.None).GetSum();
            }

            if (sum is < LeastSum or > GreatestSum)
            {
                return $"The probabilities at row {start / classes} must add up to 1, but their sum is "
                    + $"{sum.ToString(CultureInfo.InvariantCulture)}.";
            }
        }

        return null;
    }

    private static int[] EncodeLabels(ReadOnlySpan<string> labels, ClassLabels classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        return labels.IsEmpty ? throw new ArgumentException("At least one row is required.", nameof(labels))
            : classes.Encode(labels, nameof(labels));
    }

    private static int[] EncodePredictions(ReadOnlySpan<string> predictedLabels, int rows, ClassLabels classes) =>
        predictedLabels.Length == rows ? classes.Encode(predictedLabels, nameof(predictedLabels))
            : throw new ArgumentException("Supply one prediction for each label.", nameof(predictedLabels));

    private static ReadOnlySpan<double> ReadProbabilities(Tensor<double> probabilities, int rows, ClassLabels classes)
    {
        ArgumentNullException.ThrowIfNull(probabilities);
        if (probabilities.Rank != 2 || probabilities.Lengths[0] != rows || probabilities.Lengths[1] != classes.Count)
        {
            throw new ArgumentException($"Supply a matrix with one row for each label and {classes.Count} columns, one "
                + "for each class.", nameof(probabilities));
        }

        // Padding or a stride between the values needs a copy.
        if (!probabilities.TryGetSpan([0, 0], checked(rows * classes.Count), out Span<double> values))
        {
            values = new double[checked(rows * classes.Count)];
            probabilities.FlattenTo(values);
        }

        return FindInvalidRow(values, classes.Count) is { } problem
            ? throw new ArgumentException(problem, nameof(probabilities)) : values;
    }
}
