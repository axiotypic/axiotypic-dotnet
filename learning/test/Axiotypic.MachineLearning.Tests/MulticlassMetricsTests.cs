// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class MulticlassMetricsTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");

    // The observed classes get 0.7, 0.2, 0.5 and 0.1. The predicted classes are A, A, C and B.
    private static readonly string[] s_labels = ["A", "B", "C", "A"];

    private static readonly double[] s_values = [0.7, 0.2, 0.1, 0.5, 0.2, 0.3, 0.25, 0.25, 0.5, 0.1, 0.6, 0.3];

    private static Tensor<double> Probabilities => Rows(s_values);

    [Fact]
    public void LogLossIsTheMeanLogarithmOfTheObservedProbabilities()
    {
        // The product 0.7 × 0.2 × 0.5 × 0.1 is 0.007.
        Assert.Equal(-Math.Log(0.007) / 4, Metrics.MulticlassLogLoss(s_labels, Probabilities, s_classes), 1e-15);

        // Weights of 2, 1, 0 and 5 give 0.7² × 0.2 × 0.1⁵.
        Assert.Equal(-Math.Log(0.49 * 0.2 * 1e-5) / 8,
            Metrics.MulticlassLogLoss(s_labels, Probabilities, s_classes, [2, 1, 0, 5]), 1e-15);
        Assert.Equal(-Math.Log(0.007) / 4,
            Metrics.MulticlassLogLoss(s_labels, Probabilities, s_classes, [3, 3, 3, 3]), 1e-15);

        // Weights near the largest double do not overflow the mean.
        Assert.Equal(-Math.Log(0.007) / 4, Metrics.MulticlassLogLoss(s_labels, Probabilities, s_classes,
            [double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue]), 1e-15);
    }

    [Fact]
    public void TheTableHasActualClassesOnRows()
    {
        var fromProbabilities = Metrics.MulticlassDecisionsFromProbabilities(s_labels, Probabilities, s_classes);
        var fromLabels = Metrics.MulticlassDecisionsFromLabels(s_labels, ["A", "A", "C", "B"], s_classes);
        foreach (var table in new[] { fromProbabilities, fromLabels })
        {
            Assert.Equal([1, 1, 0, 1, 0, 0, 0, 0, 1], Counts(table));
            Assert.Equal([1, 1, 0, 1, 0, 0, 0, 0, 1], Weights(table));
            Assert.Equal(4, table.RowCount);
            Assert.Equal(4, table.TotalWeight);
            Assert.Equal(0.5, table.Accuracy);
            Assert.Same(s_classes, table.Classes);
        }
    }

    [Fact]
    public void WeightsChangeTheAccuracyButNotTheCounts()
    {
        double[] weights = [2, 1, 0, 5];
        var fromProbabilities = Metrics.MulticlassDecisionsFromProbabilities(s_labels, Probabilities, s_classes, weights);
        var fromLabels = Metrics.MulticlassDecisionsFromLabels(s_labels, ["A", "A", "C", "B"], s_classes, weights);
        foreach (var table in new[] { fromProbabilities, fromLabels })
        {
            Assert.Equal([1, 1, 0, 1, 0, 0, 0, 0, 1], Counts(table));
            Assert.Equal([2, 5, 0, 1, 0, 0, 0, 0, 0], Weights(table));
            Assert.Equal(4, table.RowCount);
            Assert.Equal(8, table.TotalWeight);
            Assert.Equal(0.25, table.Accuracy);
        }

        // The total is too large for a double. The accuracy is not.
        var large = Metrics.MulticlassDecisionsFromLabels(["A", "A", "B", "C"], ["A", "B", "B", "A"], s_classes,
            [double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue]);
        Assert.Equal(double.PositiveInfinity, large.TotalWeight);
        Assert.Equal(0.5, large.Accuracy);
    }

    [Fact]
    public void ReorderingTheClassesMovesOnlyTheColumns()
    {
        var reordered = new ClassLabels("C", "A", "B");
        double[] moved = [0.1, 0.7, 0.2, 0.3, 0.5, 0.2, 0.5, 0.25, 0.25, 0.3, 0.1, 0.6];
        Assert.Equal(Metrics.MulticlassLogLoss(s_labels, Probabilities, s_classes),
            Metrics.MulticlassLogLoss(s_labels, Rows(moved), reordered));
        var before = Metrics.MulticlassDecisionsFromProbabilities(s_labels, Probabilities, s_classes);
        var after = Metrics.MulticlassDecisionsFromProbabilities(s_labels, Rows(moved), reordered);
        Assert.Equal(before.Accuracy, after.Accuracy);
        foreach (var actual in s_classes.Labels)
        {
            Assert.All(s_classes.Labels, predicted =>
                Assert.Equal(before.GetCount(actual, predicted), after.GetCount(actual, predicted)));
        }
    }

    [Fact]
    public void ATieCountsForTheClassDeclaredFirst()
    {
        // B and C tie in the first row, and all three classes in the second.
        double third = 1.0 / 3;
        var rows = Rows([0.2, 0.4, 0.4, third, third, third]);
        var table = Metrics.MulticlassDecisionsFromProbabilities(["C", "C"], rows, s_classes);
        Assert.Equal(1, table.GetCount("C", "B"));
        Assert.Equal(1, table.GetCount("C", "A"));

        // The columns are now C, B and A.
        var reversed = Metrics.MulticlassDecisionsFromProbabilities(["C", "C"], Rows([0.4, 0.4, 0.2, third, third, third]),
            new("C", "B", "A"));
        Assert.Equal(2, reversed.GetCount("C", "C"));
    }

    [Fact]
    public void AClassWithoutRowsKeepsItsPlaceInTheTable()
    {
        var table = Metrics.MulticlassDecisionsFromLabels(["A", "B"], ["A", "C"], s_classes);
        Assert.Equal([1, 0, 0, 0, 0, 1, 0, 0, 0], Counts(table));
        Assert.Throws<ArgumentException>("actual", () => table.GetCount("D", "A"));
        Assert.Throws<ArgumentException>("predicted", () => table.GetWeight("A", "D"));
        Assert.Throws<ArgumentNullException>("actual", () => table.GetCount(null!, "A"));
    }

    [Fact]
    public void ManyDeclaredClassesGiveTheSameCountsAndWeightsAsTheObservedClassesAlone()
    {
        // The square of 46,341 exceeds Int32.MaxValue. Use both ends of the declared order.
        string[] labels = [.. Enumerable.Range(0, 46_341).Select(i => i.ToString(CultureInfo.InvariantCulture))];
        var all = new ClassLabels(labels);
        var few = new ClassLabels(labels[0], labels[1], labels[^1]);
        string[] actual = [labels[^1], labels[^1], labels[0], labels[1], labels[0]];
        string[] predicted = [labels[0], labels[0], labels[0], labels[^1], labels[0]];
        double[] weights = [1, 2, double.MaxValue, 0, double.MaxValue];

        foreach (var weighted in new[] { false, true })
        {
            MulticlassConfusionMatrix Table(ClassLabels classes) => weighted
                ? Metrics.MulticlassDecisionsFromLabels(actual, predicted, classes, weights)
                : Metrics.MulticlassDecisionsFromLabels(actual, predicted, classes);

            var expected = Table(few);
            var table = Table(all);
            Assert.Equal(expected.Accuracy, table.Accuracy);
            Assert.Equal(expected.TotalWeight, table.TotalWeight);
            Assert.Equal(0, table.GetCount(labels[2], labels[^1]));
            Assert.Equal(0, table.GetWeight(labels[2], labels[^1]));
            foreach (var row in few.Labels)
            {
                foreach (var column in few.Labels)
                {
                    Assert.Equal(expected.GetCount(row, column), table.GetCount(row, column));
                    Assert.Equal(expected.GetWeight(row, column), table.GetWeight(row, column));
                }
            }

            Assert.Throws<ArgumentException>("predicted", () => table.GetWeight(labels[2], "unknown"));
        }
    }

    [Fact]
    public void AZeroProbabilityForTheObservedClassGivesInfiniteLoss()
    {
        var certain = Rows([1, 0, 0, 0, 1, 0]);
        Assert.Equal(double.PositiveInfinity, Metrics.MulticlassLogLoss(["A", "C"], certain, s_classes));
        Assert.Equal(double.PositiveInfinity, Metrics.MulticlassLogLoss(["A", "C"], certain, s_classes, [1, 1e-300]));

        // Zero is not infinite loss for a class that did not occur, or in a row without weight.
        var perfect = Metrics.MulticlassLogLoss(["A", "B"], certain, s_classes);
        Assert.Equal(0, perfect);
        Assert.False(double.IsNegative(perfect));
        Assert.Equal(0, Metrics.MulticlassLogLoss(["A", "C"], certain, s_classes, [1, 0]));

        // The smallest positive double has a finite loss.
        Assert.Equal(1074 * Math.Log(2), Metrics.MulticlassLogLoss(["B"], Rows([1, double.Epsilon, 0]), s_classes), 1e-12);
    }

    [Fact]
    public void TwoClassesMatchTheMeasuresForTwoLabels()
    {
        double[] positive = [0.9, 0.5, 0.2, 0.75];
        double[] labels = [1, 0, 0, 0];
        var both = Tensor.Create([.. positive.SelectMany(p => new[] { p, 1 - p })], [4, 2]);
        var classes = new ClassLabels("yes", "no");
        string[] names = ["yes", "no", "no", "no"];
        Assert.Equal(Metrics.LogLoss(labels, positive), Metrics.MulticlassLogLoss(names, both, classes), 1e-15);

        // By default a tie is positive, which here is the class declared first.
        var expected = Metrics.DecisionsFromProbabilities(labels, positive, new LabelRule());
        var table = Metrics.MulticlassDecisionsFromProbabilities(names, both, classes);
        Assert.Equal(expected.TruePositives, table.GetCount("yes", "yes"));
        Assert.Equal(expected.FalseNegatives, table.GetCount("yes", "no"));
        Assert.Equal(expected.FalsePositives, table.GetCount("no", "yes"));
        Assert.Equal(expected.TrueNegatives, table.GetCount("no", "no"));
        Assert.Equal(expected.Accuracy, table.Accuracy);
    }

    [Theory]
    [InlineData(0.5, 0.25, 0.24, "The probabilities at row 1 must add up to 1, but their sum is 0.99.")]
    [InlineData(0.5, 0.25, 0.250002, "The probabilities at row 1 must add up to 1, but their sum is 1.000002.")]
    [InlineData(1.5, -0.25, -0.25, "Each probability at row 1 must be between 0 and 1.")]
    [InlineData(0.5, 0.5, double.NaN, "Each probability at row 1 must be between 0 and 1.")]
    public void EachRowMustHoldProbabilities(double first, double second, double third, string message)
    {
        // The invalid row is named even if it has no weight.
        var rows = Rows([1, 0, 0, first, second, third]);
        ArgumentException[] errors =
        [
            Assert.Throws<ArgumentException>("probabilities", () => Metrics.MulticlassLogLoss(["A", "A"], rows, s_classes)),
            Assert.Throws<ArgumentException>("probabilities",
                () => Metrics.MulticlassLogLoss(["A", "A"], rows, s_classes, [1, 0])),
            Assert.Throws<ArgumentException>("probabilities",
                () => Metrics.MulticlassDecisionsFromProbabilities(["A", "A"], rows, s_classes)),
        ];
        Assert.All(errors, error => Assert.StartsWith(message, error.Message, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0.6, 0.4, 0.000001, true)]
    [InlineData(0.7, 0.3, 0.000001, true)]
    [InlineData(0.6, 0.4, 0.0000010000000002, false)]
    [InlineData(0.6, 0.399999, 0, true)]
    public void TheOrderOfTheClassesDoesNotDecideWhetherARowIsValid(double a, double b, double c, bool valid)
    {
        // Each sum is next to the limit, where adding the values in another order can round to the other side.
        (string Label, double Value)[] row = [("A", a), ("B", b), ("C", c)];
        int[][] orders = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
        foreach (var order in orders)
        {
            var classes = new ClassLabels([.. order.Select(i => row[i].Label)]);
            var values = Rows([.. order.Select(i => row[i].Value)]);
            if (valid)
            {
                Assert.Equal(-Math.Log(a), Metrics.MulticlassLogLoss(["A"], values, classes));
            }
            else
            {
                Assert.Throws<ArgumentException>("probabilities", () => Metrics.MulticlassLogLoss(["A"], values, classes));
            }
        }
    }

    [Fact]
    public void ProbabilitiesInSinglePrecisionAreAccepted()
    {
        // After rounding, each row adds up to a number about 3e-8 away from 1.
        double[] rounded = [.. ((float[])[1f / 3, 1f / 3, 1f / 3]).Select(value => (double)value)];
        Assert.NotEqual(1, rounded.Sum());
        Assert.Equal(Math.Log(3), Metrics.MulticlassLogLoss(["A"], Rows(rounded), s_classes), 1e-7);
    }

    [Fact]
    public void APaddedMatrixUsesOnlyItsLogicalElements()
    {
        double[] padded = [0.7, 0.2, 0.1, double.NaN, 0.5, 0.2, 0.3];
        var view = Tensor.Create(padded, [2, 3], [4, 1]);
        Assert.Equal(-Math.Log(0.7 * 0.2) / 2, Metrics.MulticlassLogLoss(["A", "B"], view, s_classes), 1e-15);
    }

    [Fact]
    public void InvalidInputsNameTheirParameter()
    {
        Assert.Throws<ArgumentException>("labels", () => Metrics.MulticlassLogLoss([], Rows([]), s_classes));
        Assert.Throws<ArgumentException>("labels", () => Metrics.MulticlassDecisionsFromLabels([], [], s_classes));
        Assert.Throws<ArgumentNullException>("classes", () => Metrics.MulticlassLogLoss(s_labels, Probabilities, null!));
        Assert.Throws<ArgumentNullException>("probabilities", () => Metrics.MulticlassLogLoss(s_labels, null!, s_classes));
        Assert.Throws<ArgumentException>("probabilities",
            () => Metrics.MulticlassLogLoss(["A", "B", "C"], Probabilities, s_classes));
        Assert.Throws<ArgumentException>("probabilities",
            () => Metrics.MulticlassLogLoss(s_labels, Probabilities, new("A", "B", "C", "D")));
        Assert.Throws<ArgumentException>("probabilities",
            () => Metrics.MulticlassLogLoss(s_labels, Tensor.Create(s_values, [12]), s_classes));
        Assert.Throws<ArgumentException>("predictedLabels",
            () => Metrics.MulticlassDecisionsFromLabels(s_labels, ["A"], s_classes));

        var unknown = Assert.Throws<ArgumentException>("labels",
            () => Metrics.MulticlassLogLoss(["A", "B", "C", "D"], Probabilities, s_classes));
        Assert.StartsWith("The label at row 3 is not one of the declared classes.", unknown.Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("predictedLabels",
            () => Metrics.MulticlassDecisionsFromLabels(s_labels, ["A", "B", "C", "D"], s_classes));

        // The message does not repeat a label that is not declared, because it can hold data about a person.
        var table = Metrics.MulticlassDecisionsFromLabels(s_labels, s_labels, s_classes);
        unknown = Assert.Throws<ArgumentException>("actual", () => table.GetCount("private", "A"));
        Assert.StartsWith("The label is not one of the declared classes.", unknown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private", unknown.Message, StringComparison.Ordinal);
        unknown = Assert.Throws<ArgumentException>("predicted", () => table.GetWeight("A", "private"));
        Assert.DoesNotContain("private", unknown.Message, StringComparison.Ordinal);

        foreach (double[] weights in new double[][] { [1, 1, 1], [0, 0, 0, 0], [1, 1, 1, -1], [1, 1, 1, double.NaN] })
        {
            Assert.Throws<ArgumentException>("weights",
                () => Metrics.MulticlassLogLoss(s_labels, Probabilities, s_classes, weights));
            Assert.Throws<ArgumentException>("weights",
                () => Metrics.MulticlassDecisionsFromProbabilities(s_labels, Probabilities, s_classes, weights));
            Assert.Throws<ArgumentException>("weights",
                () => Metrics.MulticlassDecisionsFromLabels(s_labels, s_labels, s_classes, weights));
        }
    }

    private static Tensor<double> Rows(double[] values) => Tensor.Create(values, [values.Length / 3, 3]);

    private static int[] Counts(MulticlassConfusionMatrix table) => Cells(table, table.GetCount);

    private static double[] Weights(MulticlassConfusionMatrix table) => Cells(table, table.GetWeight);

    // One row of the table after another.
    private static T[] Cells<T>(MulticlassConfusionMatrix table, Func<string, string, T> read) =>
        [.. from actual in table.Classes.Labels from predicted in table.Classes.Labels select read(actual, predicted)];
}
