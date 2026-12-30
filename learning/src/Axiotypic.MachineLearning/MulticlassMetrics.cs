// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Scores predictions of an outcome that has exactly one of several classes.</summary>
/// <remarks>
/// <para>Supply the observed labels as text and the probabilities as a matrix with one row per observation and one column
/// per class, in the declared order. The probabilities can come from any program. Each must be from 0 to 1, and the sum of
/// a row must be within 0.00001 of 1. That allows single precision, and rounding to six decimals with fewer than 20
/// classes. No probability is changed before scoring.</para>
/// <para>A weight says how much an observation counts. Weights must be finite and nonnegative, with at least one above
/// zero. An observation with weight zero must still be valid.</para>
/// </remarks>
/// <example>
/// The model gives every row the shares 1/2, 1/4 and 1/4, so it always predicts A. Two of the four labels are A. The mean
/// loss is (2 ln 2 + 2 ln 4) / 4 = 1.5 ln 2.
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var classes = new ClassLabels("A", "B", "C");
/// string[] observed = ["A", "A", "B", "C"];
/// var x = Tensor.Create(new double[] { 1, 2, 3, 4 }, [4, 1]);
/// var probabilities = Classifiers.ClassShares(classes).Fit(x, observed).PredictProbabilities(x);
/// double loss = MulticlassMetrics.LogLoss(observed, probabilities, classes); // 1.0397
/// var decisions = MulticlassMetrics.DecisionsFromProbabilities(observed, probabilities, classes);
/// double accuracy = decisions.Accuracy; // 0.5
/// int missed = decisions.GetCount(actual: "B", predicted: "A"); // 1
/// </code>
/// </example>
public static class MulticlassMetrics
{
    // These have a class of their own. An overload in Metrics would stop an F# 11 function from compiling if it passes on
    // labels or probabilities without a type. F# does not convert a tensor for an `in` parameter, so the matrices are
    // passed by value.

    /// <summary>Returns the log loss: the mean of −ln(p), where p is the probability that the model gave to the class that
    /// occurred.</summary>
    /// <param name="labels">One declared label per observation.</param>
    /// <param name="probabilities">One row per observation and one column per class, in the declared order.</param>
    /// <param name="classes">The classes in the order of the columns.</param>
    /// <returns>The mean loss, which is 0 for a perfect prediction. It is infinite if the model gave the probability 0 to
    /// a class that occurred. The probabilities are never moved away from 0 to avoid that.</returns>
    /// <exception cref="ArgumentException">There are no rows, the shapes differ, a label was not declared, or a row does
    /// not hold probabilities that add up to 1.</exception>
    public static double LogLoss(ReadOnlySpan<string> labels, ReadOnlyTensorSpan<double> probabilities,
        ClassLabels classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        return MeanLoss(Read(Encode(labels, classes), probabilities, classes).Given, []);
    }

    /// <summary>Returns the weighted log loss: the weighted mean of −ln(p), where p is the probability that the model gave
    /// to the class that occurred.</summary>
    /// <param name="labels">One declared label per observation.</param>
    /// <param name="probabilities">One row per observation and one column per class, in the declared order.</param>
    /// <param name="classes">The classes in the order of the columns.</param>
    /// <param name="weights">One finite weight of 0 or more per observation, with at least one above 0.</param>
    /// <returns>The mean loss. It is infinite if the model gave the probability 0 to a class that occurred in an
    /// observation with a weight above 0.</returns>
    /// <exception cref="ArgumentException">There are no rows, the shapes differ, a label was not declared, a row does not
    /// hold probabilities that add up to 1, or the weights are not valid.</exception>
    public static double LogLoss(ReadOnlySpan<string> labels, ReadOnlyTensorSpan<double> probabilities,
        ClassLabels classes, ReadOnlySpan<double> weights)
    {
        ArgumentNullException.ThrowIfNull(classes);
        var actual = Encode(labels, classes);
        RowWeights.Check(weights, actual.Length);
        return MeanLoss(Read(actual, probabilities, classes).Given, weights);
    }

    /// <summary>Counts each combination of an observed and a predicted label.</summary>
    /// <param name="labels">One declared label per observation.</param>
    /// <param name="predictedLabels">One predicted label per observation, from the same classes.</param>
    /// <param name="classes">The classes in the order of the rows and columns of the result.</param>
    /// <returns>Counts with the observed classes on the rows and the predicted classes on the columns.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, or a label was not declared.</exception>
    public static MulticlassConfusionMatrix DecisionsFromLabels(ReadOnlySpan<string> labels,
        ReadOnlySpan<string> predictedLabels, ClassLabels classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        var actual = Encode(labels, classes);
        return new(classes, actual, EncodePredicted(predictedLabels, actual.Length, classes), []);
    }

    /// <summary>Counts each combination of an observed and a predicted label, and sums the weights.</summary>
    /// <param name="labels">One declared label per observation.</param>
    /// <param name="predictedLabels">One predicted label per observation, from the same classes.</param>
    /// <param name="classes">The classes in the order of the rows and columns of the result.</param>
    /// <param name="weights">One finite weight of 0 or more per observation, with at least one above 0.</param>
    /// <returns>Counts and weights with the observed classes on the rows and the predicted classes on the columns.</returns>
    /// <exception cref="ArgumentException">There are no rows, the lengths differ, a label was not declared, or the weights
    /// are not valid.</exception>
    public static MulticlassConfusionMatrix DecisionsFromLabels(ReadOnlySpan<string> labels,
        ReadOnlySpan<string> predictedLabels, ClassLabels classes, ReadOnlySpan<double> weights)
    {
        ArgumentNullException.ThrowIfNull(classes);
        var actual = Encode(labels, classes);
        var predicted = EncodePredicted(predictedLabels, actual.Length, classes);
        RowWeights.Check(weights, actual.Length);
        return new(classes, actual, predicted, weights);
    }

    /// <summary>Picks the class with the highest probability in each row, then counts the predictions.</summary>
    /// <remarks>If several classes share the highest probability, the prediction is the one declared first.</remarks>
    /// <param name="labels">One declared label per observation.</param>
    /// <param name="probabilities">One row per observation and one column per class, in the declared order.</param>
    /// <param name="classes">The classes in the order of the columns.</param>
    /// <returns>Counts with the observed classes on the rows and the predicted classes on the columns.</returns>
    /// <exception cref="ArgumentException">There are no rows, the shapes differ, a label was not declared, or a row does
    /// not hold probabilities that add up to 1.</exception>
    public static MulticlassConfusionMatrix DecisionsFromProbabilities(ReadOnlySpan<string> labels,
        ReadOnlyTensorSpan<double> probabilities, ClassLabels classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        var actual = Encode(labels, classes);
        return new(classes, actual, Read(actual, probabilities, classes).Predicted, []);
    }

    /// <summary>Picks the class with the highest probability in each row, then counts the predictions and sums the
    /// weights.</summary>
    /// <remarks>If several classes share the highest probability, the prediction is the one declared first.</remarks>
    /// <param name="labels">One declared label per observation.</param>
    /// <param name="probabilities">One row per observation and one column per class, in the declared order.</param>
    /// <param name="classes">The classes in the order of the columns.</param>
    /// <param name="weights">One finite weight of 0 or more per observation, with at least one above 0.</param>
    /// <returns>Counts and weights with the observed classes on the rows and the predicted classes on the columns.</returns>
    /// <exception cref="ArgumentException">There are no rows, the shapes differ, a label was not declared, a row does not
    /// hold probabilities that add up to 1, or the weights are not valid.</exception>
    public static MulticlassConfusionMatrix DecisionsFromProbabilities(ReadOnlySpan<string> labels,
        ReadOnlyTensorSpan<double> probabilities, ClassLabels classes, ReadOnlySpan<double> weights)
    {
        ArgumentNullException.ThrowIfNull(classes);
        var actual = Encode(labels, classes);
        RowWeights.Check(weights, actual.Length);
        return new(classes, actual, Read(actual, probabilities, classes).Predicted, weights);
    }

    // Checks every row. Returns the probability given to each class that occurred, and the column of each prediction.
    internal static (double[] Given, int[] Predicted) Read(ReadOnlySpan<int> actual,
        in ReadOnlyTensorSpan<double> probabilities, ClassLabels classes)
    {
        if (ProbabilityRows.CheckShape(probabilities, classes.Count, nameof(probabilities)) != actual.Length)
        {
            throw new ArgumentException("Supply one row of probabilities for each label.", nameof(probabilities));
        }

        var given = new double[actual.Length];
        var predicted = new int[actual.Length];
        double[]? buffer = null;
        for (var row = 0; row < actual.Length; row++)
        {
            var values = DenseData.ReadRow(probabilities, row, ref buffer);
            predicted[row] = ProbabilityRows.Pick(values, row, nameof(probabilities));
            given[row] = values[actual[row]];
        }

        return (given, predicted);
    }

    // The mean of −ln(p). No weights count each row once. If every weight is 0, the mean is not a number.
    internal static double MeanLoss(ReadOnlySpan<double> given, ReadOnlySpan<double> weights)
    {
        if (RowWeights.FindPositive(weights) is { } rows)
        {
            given = RowWeights.Select(given, rows);
            weights = RowWeights.Select(weights, rows);
        }

        if (given.IsEmpty)
        {
            return double.NaN;
        }

        if (given.Contains(0))
        {
            return double.PositiveInfinity;
        }

        var losses = new double[given.Length];
        for (var row = 0; row < losses.Length; row++)
        {
            // Subtracting from 0 gives a perfect prediction a loss of 0 and not −0.
            losses[row] = 0 - Math.Log(given[row]);
        }

        // Equal weights give the same bits as none.
        if (!weights.IsEmpty && weights.ContainsAnyExcept(weights[0]))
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

    private static int[] Encode(ReadOnlySpan<string> labels, ClassLabels classes) => labels.IsEmpty
        ? throw new ArgumentException("At least one row is required.", nameof(labels))
        : classes.EncodeTargets(labels, nameof(labels));

    private static int[] EncodePredicted(ReadOnlySpan<string> predictedLabels, int rows, ClassLabels classes) =>
        predictedLabels.Length == rows
            ? classes.EncodeTargets(predictedLabels, nameof(predictedLabels))
            : throw new ArgumentException("Supply one prediction for each label.", nameof(predictedLabels));
}
