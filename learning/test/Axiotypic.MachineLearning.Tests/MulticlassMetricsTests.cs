// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class MulticlassMetricsTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheBaselineScoresAsWorkedOutByHand()
    {
        string[] y = ["A", "A", "B", "C"];
        var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
        var model = Classifiers.ClassShares(s_classes).Fit(x, y, cancellationToken: Token);
        var probabilities = model.PredictProbabilities(x);

        // The losses are ln 2, ln 2, ln 4 and ln 4, and ln 4 = 2 ln 2.
        Assert.Equal(1.5 * Math.Log(2), MulticlassMetrics.LogLoss(y, probabilities, s_classes), 1e-15);
        foreach (var decisions in new[]
        {
            MulticlassMetrics.DecisionsFromProbabilities(y, probabilities, s_classes),
            MulticlassMetrics.DecisionsFromLabels(y, model.PredictLabels(x), s_classes),
        })
        {
            Assert.Equal(0.5, decisions.Accuracy);
            Assert.Equal([3, 3], decisions.Counts.Lengths);
            Assert.Equal([2, 0, 0, 1, 0, 0, 1, 0, 0], Values(decisions.Counts));
            Assert.Equal([2, 0, 0, 1, 0, 0, 1, 0, 0], Values(decisions.Weights));
            Assert.Equal(4, decisions.RowCount);
            Assert.Equal(4, decisions.TotalWeight);
            Assert.Same(s_classes, decisions.Classes);
        }
    }

    [Fact]
    public void ActualClassesAreOnTheRows()
    {
        var decisions = MulticlassMetrics.DecisionsFromLabels(["A", "A", "A", "B", "C", "C"], ["B", "B", "A", "C", "C", "A"], s_classes);
        Assert.Equal([1, 2, 0, 0, 0, 1, 1, 0, 1], Values(decisions.Counts));
        Assert.Equal(2, decisions.GetCount(actual: "A", predicted: "B"));
        Assert.Equal(0, decisions.GetCount(actual: "B", predicted: "A"));
        Assert.Equal(2, decisions.GetWeight(actual: "A", predicted: "B"));
        Assert.Equal(1.0 / 3, decisions.Accuracy);

        // An undeclared label can come from data about a person, so the message does not repeat it.
        var unknown = Assert.Throws<ArgumentException>("actual", () => decisions.GetCount("private", "A"));
        Assert.StartsWith("The label is not one of the 3 declared classes.", unknown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private", unknown.Message, StringComparison.Ordinal);
        unknown = Assert.Throws<ArgumentException>("predicted", () => decisions.GetWeight("A", "private"));
        Assert.DoesNotContain("private", unknown.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("actual", () => decisions.GetCount(null!, "A"));
        Assert.Throws<ArgumentNullException>("predicted", () => decisions.GetWeight("A", null!));
    }

    [Fact]
    public void AnotherClassOrderMovesTheCountsAndKeepsTheScores()
    {
        string[] y = ["A", "C", "B", "C", "A"];
        double[] weights = [0.3, 2, 0.7, 1e-3, 5];

        // Rows 2 and 4 have a tie. In row 2 it is between B and C, and in row 4 between A and B.
        double[][] values = [[0.7, 0.2, 0.1], [0.6, 0.3, 0.1], [0.2, 0.4, 0.4], [0.1, 0.15, 0.75], [0.45, 0.45, 0.1]];
        var expected = Matrix([0, 1, 2]);
        var loss = MulticlassMetrics.LogLoss(y, expected, s_classes);
        var weightedLoss = MulticlassMetrics.LogLoss(y, expected, s_classes, weights);
        Assert.Equal(-(Math.Log(0.7) + Math.Log(0.1) + Math.Log(0.4) + Math.Log(0.75) + Math.Log(0.45)) / 5, loss, 1e-15);
        foreach (var order in new int[][] { [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0] })
        {
            var classes = new ClassLabels(order.Select(column => s_classes[column]));
            var probabilities = Matrix(order);
            Assert.Equal(loss, MulticlassMetrics.LogLoss(y, probabilities, classes));
            Assert.Equal(weightedLoss, MulticlassMetrics.LogLoss(y, probabilities, classes, weights));

            // The tied rows go to the class that this order declares first. The others keep their predictions.
            string[] predicted = ["A", "A", First("B", "C"), "C", First("A", "B")];
            Assert.Equal(predicted, classes.PickLabels(probabilities));
            var decisions = MulticlassMetrics.DecisionsFromProbabilities(y, probabilities, classes, weights);
            var original = MulticlassMetrics.DecisionsFromLabels(y, predicted, s_classes, weights);
            Assert.Equal(original.Accuracy, decisions.Accuracy);
            foreach (var actual in classes)
            {
                foreach (var prediction in classes)
                {
                    Assert.Equal(original.GetCount(actual, prediction), decisions.GetCount(actual, prediction));
                    Assert.Equal(original.GetWeight(actual, prediction), decisions.GetWeight(actual, prediction));
                    Assert.Equal(decisions.GetCount(actual, prediction),
                        decisions.Counts[classes.IndexOf(actual), classes.IndexOf(prediction)]);
                }
            }

            string First(string one, string other) => classes.IndexOf(one) < classes.IndexOf(other) ? one : other;
        }

        Tensor<double> Matrix(int[] order) => Tensor.Create(
            [.. values.SelectMany(row => order.Select(column => row[column]))], [y.Length, 3]);
    }

    [Fact]
    public void WeightsCountObservationsForMoreOrLess()
    {
        string[] y = ["A", "B", "C", "B"];
        var probabilities = Tensor.Create([0.5, 0.25, 0.25, 0.25, 0.5, 0.25, 0.5, 0.25, 0.25, 0.75, 0.125, 0.125], [4, 3]);
        double[] weights = [3, 1, 2, 0];

        // The losses are ln 2, ln 2, ln 4 and ln 8. The last one has no weight.
        Assert.Equal(8 / 6.0 * Math.Log(2), MulticlassMetrics.LogLoss(y, probabilities, s_classes, weights), 1e-15);
        var decisions = MulticlassMetrics.DecisionsFromProbabilities(y, probabilities, s_classes, weights);
        Assert.Equal(4 / 6.0, decisions.Accuracy);
        Assert.Equal(4, decisions.RowCount);
        Assert.Equal(6, decisions.TotalWeight);

        // The counts include the row without weight, which has the class B and the prediction A.
        Assert.Equal([1, 0, 0, 1, 1, 0, 1, 0, 0], Values(decisions.Counts));
        Assert.Equal([3, 0, 0, 0, 1, 0, 2, 0, 0], Values(decisions.Weights));

        // Equal weights give the same bits as none.
        Assert.Equal(MulticlassMetrics.LogLoss(y, probabilities, s_classes),
            MulticlassMetrics.LogLoss(y, probabilities, s_classes, [0.1, 0.1, 0.1, 0.1]));
    }

    [Fact]
    public void WeightsOfOneGiveTheSameTableAsNone()
    {
        string[] y = ["A", "B", "C", "B", "A", "C", "C"];
        string[] predicted = ["A", "C", "C", "B", "B", "C", "A"];
        var none = MulticlassMetrics.DecisionsFromLabels(y, predicted, s_classes);
        var ones = MulticlassMetrics.DecisionsFromLabels(y, predicted, s_classes, [1, 1, 1, 1, 1, 1, 1]);
        Assert.Equal(4 / 7.0, none.Accuracy);
        Assert.Equal(ones.Accuracy, none.Accuracy);
        Assert.Equal(7, none.TotalWeight);
        Assert.Equal(ones.TotalWeight, none.TotalWeight);
        Assert.Equal(Values(ones.Counts), Values(none.Counts));
        Assert.Equal(Values(ones.Weights), Values(none.Weights));
    }

    [Fact]
    public void AnUnweightedTableAllocatesLittleMoreThanItsCells()
    {
        // The counts and weights of 1,024 classes need 12 MiB.
        var classes = new ClassLabels(Enumerable.Range(0, 1024).Select(i => $"class {i}"));
        string[] y = ["class 7"];
        var allocated = AllocationCounter.Allocated(() => MulticlassMetrics.DecisionsFromLabels(y, y, classes));
        Assert.InRange(allocated, 12L << 20, 13L << 20);
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(double.Epsilon)]
    public void ExtremeWeightsKeepTheirScores(double unit)
    {
        string[] y = ["A", "B", "A"];
        var probabilities = Tensor.Create([0.5, 0.25, 0.25, 0.5, 0.25, 0.25, 0.5, 0.25, 0.25], [3, 3]);
        double[] weights = [unit, unit, unit];
        Assert.Equal(4 / 3.0 * Math.Log(2), MulticlassMetrics.LogLoss(y, probabilities, s_classes, weights), 1e-15);
        var decisions = MulticlassMetrics.DecisionsFromProbabilities(y, probabilities, s_classes, weights);
        Assert.Equal(2 / 3.0, decisions.Accuracy);
        Assert.Equal(3 * unit, decisions.TotalWeight);
        Assert.Equal(2 * unit, decisions.GetWeight("A", "A"));
    }

    [Fact]
    public void AZeroProbabilityForTheClassThatOccurredCostsAnInfiniteLoss()
    {
        var probabilities = Tensor.Create<double>([1, 0, 0, 0, 1, 0], [2, 3]);
        Assert.Equal(double.PositiveInfinity, MulticlassMetrics.LogLoss(["A", "C"], probabilities, s_classes));
        Assert.Equal(double.PositiveInfinity, MulticlassMetrics.LogLoss(["A", "C"], probabilities, s_classes, [1, 1e-300]));

        // It costs nothing if the row has no weight, or if the zero is for another class.
        Assert.Equal(0, MulticlassMetrics.LogLoss(["A", "C"], probabilities, s_classes, [1, 0]));
        var perfect = MulticlassMetrics.LogLoss(["A", "B"], probabilities, s_classes);
        Assert.Equal(0, perfect);
        Assert.False(double.IsNegative(perfect));

        // The smallest positive probability still has a finite loss.
        var tiny = Tensor.Create([1, double.Epsilon, 0], [1, 3]);
        Assert.Equal(1074 * Math.Log(2), MulticlassMetrics.LogLoss(["B"], tiny, s_classes), 1e-12);
    }

    [Fact]
    public void TwoClassesScoreLikeTheMetricsForTwoLabels()
    {
        // Each probability has an exact complement, so both ways read the same values.
        double[] positive = [0.25, 0.75, 0.5, 0.625, 0.125, 0.875];
        double[] observed = [0, 1, 1, 0, 0, 1];
        double[] weights = [1, 2, 0.5, 3, 0, 4];
        string[] y = [.. observed.Select(label => label == 1 ? "yes" : "no")];
        var classes = new ClassLabels("yes", "no");
        var probabilities = Tensor.Create([.. positive.SelectMany(p => new[] { p, 1 - p })], [6, 2]);
        Assert.Equal(Metrics.LogLoss(observed, positive), MulticlassMetrics.LogLoss(y, probabilities, classes), 1e-15);
        Assert.Equal(Metrics.LogLoss(observed, positive, weights),
            MulticlassMetrics.LogLoss(y, probabilities, classes, weights), 1e-15);

        // Row 2 has a tie. The default rule for two labels gives it the positive label, which is declared first here.
        var expected = Metrics.DecisionsFromProbabilities(observed, positive, new LabelRule(), weights);
        var decisions = MulticlassMetrics.DecisionsFromProbabilities(y, probabilities, classes, weights);
        Assert.Equal(expected.Accuracy, decisions.Accuracy);
        Assert.Equal(expected.TruePositives, decisions.GetCount("yes", "yes"));
        Assert.Equal(expected.FalsePositives, decisions.GetCount("no", "yes"));
        Assert.Equal(expected.FalseNegatives, decisions.GetCount("yes", "no"));
        Assert.Equal(expected.TrueNegatives, decisions.GetCount("no", "no"));
    }

    [Fact]
    public void AClassThatNoRowHasKeepsItsPlace()
    {
        var decisions = MulticlassMetrics.DecisionsFromLabels(["A", "C"], ["C", "C"], s_classes);
        Assert.Equal([0, 0, 1, 0, 0, 0, 0, 0, 1], Values(decisions.Counts));
        var probabilities = Tensor.Create([0.25, 0.5, 0.25, 0.25, 0.25, 0.5], [2, 3]);
        Assert.Equal(1.5 * Math.Log(2), MulticlassMetrics.LogLoss(["A", "C"], probabilities, s_classes), 1e-15);
    }

    [Fact]
    public void InvalidInputsAreRefused()
    {
        var one = Tensor.Create([0.5, 0.25, 0.25], [1, 3]);
        var two = Tensor.Create([0.5, 0.25, 0.25, 0.5, 0.25, 0.25], [2, 3]);
        var bad = Tensor.Create([0.5, 0.25, 0.25, 0.5, 0.5, 0.5], [2, 3]);
        foreach (var (labels, probabilities, parameter) in new (string[], Tensor<double>, string)[]
        {
            ([], Tensor.Create<double>([], [0, 3]), "labels"),
            (["D"], one, "labels"),
            ([null!], one, "labels"),
            (["A", "B"], one, "probabilities"),
            (["A"], two, "probabilities"),
            (["A", "B"], bad, "probabilities"),
            (["A"], Tensor.Create([0.5, 0.5], [1, 2]), "probabilities"),
        })
        {
            double[] weights = [.. labels.Select(_ => 1.0)];
            Assert.Throws<ArgumentException>(parameter, () => MulticlassMetrics.LogLoss(labels, probabilities, s_classes));
            Assert.Throws<ArgumentException>(parameter, () => MulticlassMetrics.LogLoss(labels, probabilities, s_classes, weights));
            Assert.Throws<ArgumentException>(parameter,
                () => MulticlassMetrics.DecisionsFromProbabilities(labels, probabilities, s_classes));
            Assert.Throws<ArgumentException>(parameter,
                () => MulticlassMetrics.DecisionsFromProbabilities(labels, probabilities, s_classes, weights));
        }

        foreach (var (labels, predicted, parameter) in new (string[], string[], string)[]
        {
            ([], [], "labels"),
            (["D"], ["A"], "labels"),
            (["A"], ["D"], "predictedLabels"),
            (["A"], [null!], "predictedLabels"),
            (["A", "B"], ["A"], "predictedLabels"),
        })
        {
            double[] weights = [.. labels.Select(_ => 1.0)];
            Assert.Throws<ArgumentException>(parameter, () => MulticlassMetrics.DecisionsFromLabels(labels, predicted, s_classes));
            Assert.Throws<ArgumentException>(parameter,
                () => MulticlassMetrics.DecisionsFromLabels(labels, predicted, s_classes, weights));
        }

        // A row that has no weight still has to be valid.
        Assert.Throws<ArgumentException>("probabilities", () => MulticlassMetrics.LogLoss(["A", "B"], bad, s_classes, [1, 0]));
        Assert.Throws<ArgumentException>("labels", () => MulticlassMetrics.LogLoss(["A", "D"], two, s_classes, [1, 0]));
        foreach (var weights in new double[][] { [], [1], [1, 1, 1], [0, 0], [1, -1], [1, double.NaN], [1, double.PositiveInfinity] })
        {
            Assert.Throws<ArgumentException>("weights", () => MulticlassMetrics.LogLoss(["A", "B"], two, s_classes, weights));
            Assert.Throws<ArgumentException>("weights",
                () => MulticlassMetrics.DecisionsFromProbabilities(["A", "B"], two, s_classes, weights));
            Assert.Throws<ArgumentException>("weights",
                () => MulticlassMetrics.DecisionsFromLabels(["A", "B"], ["A", "B"], s_classes, weights));
        }
    }

    [Fact]
    public void TheClassesCannotBeNull()
    {
        string[] y = ["A"];
        var one = Tensor.Create([0.5, 0.5], [1, 2]);
        double[] weights = [1];
        Assert.Throws<ArgumentNullException>("classes", () => MulticlassMetrics.LogLoss(y, one, null!));
        Assert.Throws<ArgumentNullException>("classes", () => MulticlassMetrics.LogLoss(y, one, null!, weights));
        Assert.Throws<ArgumentNullException>("classes", () => MulticlassMetrics.DecisionsFromLabels(y, y, null!));
        Assert.Throws<ArgumentNullException>("classes", () => MulticlassMetrics.DecisionsFromLabels(y, y, null!, weights));
        Assert.Throws<ArgumentNullException>("classes", () => MulticlassMetrics.DecisionsFromProbabilities(y, one, null!));
        Assert.Throws<ArgumentNullException>("classes", () => MulticlassMetrics.DecisionsFromProbabilities(y, one, null!, weights));
    }

    private static T[] Values<T>(ReadOnlyTensorSpan<T> matrix)
    {
        var values = new T[matrix.FlattenedLength];
        matrix.FlattenTo(values);
        return values;
    }
}
