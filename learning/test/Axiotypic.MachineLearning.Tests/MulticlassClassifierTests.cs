// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class MulticlassClassifierTests
{
    private static readonly string[] s_labels = ["A", "A", "B", "C"];
    private static readonly Tensor<double> s_x = Column([5, 6, 7, 8]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("A", "B", "C")]
    [InlineData("A", "C", "B")]
    [InlineData("B", "A", "C")]
    [InlineData("B", "C", "A")]
    [InlineData("C", "A", "B")]
    [InlineData("C", "B", "A")]
    public void TheBaselineGivesEachClassItsShareInTheDeclaredOrder(string first, string second, string third)
    {
        var classes = new ClassLabels(first, second, third);
        var model = Classifiers.ClassShares(classes).Fit(s_x, s_labels, cancellationToken: Token);
        double[] shares = [.. classes.Labels.Select(label => label == "A" ? 0.5 : 0.25)];
        Assert.Equal(shares, model.Shares);
        Assert.Same(classes, model.Classes);
        Assert.Equal(1, model.FeatureCount);

        var probabilities = model.PredictProbabilities(s_x);
        Assert.Equal([4, 3], probabilities.Lengths.ToArray());
        Assert.Equal([.. shares, .. shares, .. shares, .. shares], probabilities.ToArray());
        Assert.Equal(["A", "A", "A", "A"], model.PredictLabels(s_x));

        // The losses are ln(2) twice and ln(4) twice.
        Assert.Equal(1.5 * Math.Log(2), Metrics.MulticlassLogLoss(s_labels, probabilities, classes), 1e-15);

        // Every prediction is A, so only that column has counts.
        var table = Metrics.MulticlassDecisionsFromProbabilities(s_labels, probabilities, classes);
        Assert.Equal(0.5, table.Accuracy);
        Assert.Equal([2, 1, 1], ((string[])["A", "B", "C"]).Select(actual => table.GetCount(actual, "A")));
        Assert.All(classes.Labels, actual =>
        {
            Assert.Equal(0, table.GetCount(actual, "B"));
            Assert.Equal(0, table.GetCount(actual, "C"));
        });
    }

    [Theory]
    [InlineData("A", "B", "C", "A")]
    [InlineData("C", "A", "B", "A")]
    [InlineData("C", "B", "A", "B")]
    public void ATieGoesToTheClassDeclaredFirst(string first, string second, string third, string expected)
    {
        // A and B have two rows each. The rows of B come first, which must not matter.
        string[] y = ["B", "B", "A", "C", "A"];
        var x = Column([1, 2, 3, 4, 5]);
        var plan = Classifiers.ClassShares(new(first, second, third));
        Assert.Equal([expected], plan.Fit(x, y, cancellationToken: Token).PredictLabels(Column([0])));

        // Equal weights tie too, although adding them in turn rounds differently: 0.1 + 0.2 + 0.3 is above 0.3 + 0.2 + 0.1.
        double[] weights = [0.1, 0.2, 0.3, 0.01, 0.3, 0.2, 0.1];
        var tied = plan.FitWeighted(Column([1, 2, 3, 4, 5, 6, 7]), ["B", "B", "B", "C", "A", "A", "A"], weights,
            cancellationToken: Token);
        Assert.Equal([expected], tied.PredictLabels(Column([0])));
    }

    [Fact]
    public void ARareClassKeepsItsColumn()
    {
        var y = new string[1000];
        Array.Fill(y, "common");
        y[617] = "rare";
        var classes = new ClassLabels("rare", "common");
        var plan = Classifiers.ClassShares(classes);
        var x = Column(new double[1000]);
        Assert.Equal([0.001, 0.999], plan.Fit(x, y, cancellationToken: Token).Shares);

        // A tiny weight still counts, even where subtracting the other class from the total would give 0.
        var weights = new double[1000];
        Array.Fill(weights, 1);
        weights[617] = 1e-300;
        Assert.Equal([1e-300 / 999, 1], plan.FitWeighted(x, y, weights, cancellationToken: Token).Shares);
    }

    [Fact]
    public void WeightsOfWholeNumbersMatchRepeatedRows()
    {
        var plan = Classifiers.ClassShares(new("C", "A", "B"));
        string[] y = ["A", "B", "A", "C", "B"];
        var weighted = plan.FitWeighted(Column([1, 2, 3, 4, 5]), y, [3, 1, 2, 4, 0], cancellationToken: Token);
        string[] repeated = ["A", "A", "A", "B", "A", "A", "C", "C", "C", "C"];
        var copies = plan.Fit(Column(new double[10]), repeated, cancellationToken: Token);
        Assert.Equal([0.4, 0.5, 0.1], weighted.Shares);
        Assert.Equal(copies.Shares, weighted.Shares);
    }

    [Fact]
    public void LargeWeightsDoNotOverflowTheShares()
    {
        var model = Classifiers.ClassShares(new("A", "B", "C")).FitWeighted(s_x, s_labels,
            [double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue], cancellationToken: Token);
        Assert.Equal([0.5, 0.25, 0.25], model.Shares);
    }

    [Fact]
    public void EveryDeclaredClassNeedsATrainingRow()
    {
        var plan = Classifiers.ClassShares(new("D", "A", "B", "C", "E"));
        var absent = Assert.Throws<ArgumentException>("targets", () => plan.Fit(s_x, s_labels, cancellationToken: Token));
        Assert.StartsWith("The training rows have no example of classes 'D', 'E'.", absent.Message, StringComparison.Ordinal);

        plan = Classifiers.ClassShares(new("A", "B", "C"));
        var weightless = Assert.Throws<ArgumentException>("targets",
            () => plan.FitWeighted(s_x, s_labels, [1, 1, 1, 0], cancellationToken: Token));
        Assert.StartsWith("The training rows with a weight above 0 have no example of class 'C'.", weightless.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidTrainingDataNameTheirParameter()
    {
        var plan = Classifiers.ClassShares(new("A", "B", "C"));
        Assert.Throws<ArgumentNullException>("classes", () => Classifiers.ClassShares(null!));
        Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!, s_labels, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets", () => plan.Fit(s_x, null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(s_x, ["A", "B", "C"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features",
            () => plan.Fit(Column([1, double.NaN, 3, 4]), s_labels, cancellationToken: Token));
        Assert.Throws<ArgumentException>("weights",
            () => plan.FitWeighted(s_x, s_labels, [1, 1, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("weights",
            () => plan.FitWeighted(s_x, s_labels, [1, 1, -1, 1], cancellationToken: Token));

        // A label must be valid even in a row without weight.
        var unknown = Assert.Throws<ArgumentException>("targets",
            () => plan.FitWeighted(s_x, ["A", "B", "D", "C"], [1, 1, 0, 1], cancellationToken: Token));
        Assert.StartsWith("The label at row 2 is not one of the declared classes.", unknown.Message,
            StringComparison.Ordinal);
        Assert.Throws<OperationCanceledException>(
            () => plan.Fit(s_x, s_labels, cancellationToken: new CancellationToken(true)));
        Assert.Throws<OperationCanceledException>(
            () => plan.FitWeighted(s_x, s_labels, [1, 2, 3, 4], cancellationToken: new CancellationToken(true)));
    }

    [Fact]
    public void AModelChecksTheFeaturesAndTheDestination()
    {
        var model = Classifiers.ClassShares(new("A", "B", "C")).Fit(s_x, s_labels, cancellationToken: Token);
        Assert.Throws<ArgumentException>("features", () => model.PredictProbabilities(Tensor.Create(new double[4], [2, 2])));
        Assert.Throws<ArgumentException>("features", () => model.PredictLabels(Column([double.PositiveInfinity])));
        Assert.Throws<ArgumentException>("destination", () => model.PredictProbabilitiesInto(s_x, new double[4]));
        var shared = new double[8];
        Assert.Throws<ArgumentException>("destination",
            () => model.PredictProbabilitiesInto(new ReadOnlyTensorSpan<double>(shared, [2, 1]), shared.AsSpan(1, 6)));
        Assert.All(shared, value => Assert.Equal(0, value));

        var none = Tensor.Create(Array.Empty<double>(), [0, 1]);
        Assert.Equal([0, 3], model.PredictProbabilities(none).Lengths.ToArray());
        Assert.Empty(model.PredictLabels(none));
        model.PredictProbabilitiesInto(none, []);
    }

    [Fact]
    public void NumericFeaturesConvertForFittingAndPrediction()
    {
        var plan = new DistanceClassifier(new("B", "A", "C"));
        int[] values = [0, 2, 10, 20, 22];
        string[] y = ["A", "A", "B", "C", "C"];
        var converted = Column([.. values.Select(value => (double)value)]);
        var expected = plan.Fit(converted, y, cancellationToken: Token);
        var integers = Tensor.Create(values, [5, 1]);
        var model = plan.FitNumeric(integers, y, cancellationToken: Token);
        Assert.Equal([10.0, 1, 21], model.Means);
        var probabilities = expected.PredictProbabilities(converted).ToArray();
        Assert.Equal(probabilities, model.PredictProbabilities(integers).ToArray());
        Assert.Equal(["A", "A", "B", "C", "C"], model.PredictLabels(integers));
        var output = new double[15];
        model.PredictProbabilitiesInto(integers.AsReadOnlyTensorSpan(), output);
        Assert.Equal(probabilities, output);
        Assert.Throws<ArgumentException>("destination",
            () => model.PredictProbabilitiesInto(integers.AsReadOnlyTensorSpan(), new double[5]));
        Assert.Throws<ArgumentException>("features",
            () => plan.FitNumeric(Tensor.Create(new float[] { 1, 2, float.NaN, 4, 5 }, [5, 1]), y, cancellationToken: Token));
    }

    [Fact]
    public void ADerivedClassifierGetsOnlyRowsWithWeight()
    {
        // The row without weight would move the mean of A from 1 to 34.
        var plan = new DistanceClassifier(new("B", "A", "C"));
        string[] y = ["A", "A", "B", "A", "C"];
        var x = Column([0, 2, 10, 100, 20]);
        var ones = plan.FitWeighted(x, y, [1, 1, 1, 0, 1], cancellationToken: Token);
        Assert.Equal([10.0, 1, 20], ones.Means);
        var weighted = plan.FitWeighted(x, y, [3, 1, 1, 0, 1], cancellationToken: Token);
        Assert.Equal([10, 0.5, 20], weighted.Means);

        var unweighted = new DistanceClassifier(new("B", "A", "C"), acceptsWeights: false);
        Assert.Throws<NotSupportedException>(() => unweighted.FitWeighted(x, y, [1, 1, 1, 0, 1], cancellationToken: Token));
    }

    [Fact]
    public void AStridedMatrixUsesOnlyItsLogicalElements()
    {
        // The rows are 0, 2, 10 and 20. NaN is padding.
        double[] padded = [0, double.NaN, 2, double.NaN, 10, double.NaN, 20];
        var plan = new DistanceClassifier(new("A", "B", "C"));
        var view = new ReadOnlyTensorSpan<double>(padded, [4, 1], [2, 0]);
        var model = plan.FitSpan(view, ["A", "A", "B", "C"], cancellationToken: Token);
        Assert.Equal([1.0, 10, 20], model.Means);
        var output = new double[12];
        model.PredictProbabilitiesInto(view, output);
        Assert.Equal(model.PredictProbabilities(Column([0, 2, 10, 20])).ToArray(), output);
        var weighted = plan.FitWeightedSpan(view, ["A", "A", "B", "C"], [1, 3, 1, 1], cancellationToken: Token);
        Assert.Equal([1.5, 10, 20], weighted.Means);
    }

    [Fact]
    public void LabelsComeFromABatchOfRowsAtATime()
    {
        // All the probabilities at once would need 1,600 KB. The nearest mean decides each label.
        const int Classes = 1024;
        const int Rows = 200;
        var labels = new ClassLabels([.. Enumerable.Range(0, Classes).Select(i => $"class {i}")]);
        var sizes = new List<int>();
        var model = new DistanceModel(labels, [.. Enumerable.Range(0, Classes).Select(i => (double)i)]) { OnPredict = sizes.Add };
        double[] nearest = [.. Enumerable.Range(0, Rows).Select(row => (double)(row * 37 % Classes))];
        Assert.Equal(nearest.Select(i => $"class {i}"), model.PredictLabels(Column(nearest)));
        Assert.Equal(Rows * Classes, sizes.Sum());
        Assert.All(sizes, size => Assert.InRange(size, Classes, 1 << 16));

        // A row with more classes than a batch holds values is a batch of its own.
        var wide = new ClassLabels([.. Enumerable.Range(0, 70_000).Select(i => $"class {i}")]);
        var many = new DistanceModel(wide, [.. Enumerable.Range(0, 70_000).Select(i => (double)i)]);
        Assert.Equal(["class 69999", "class 3"], many.PredictLabels(Column([69_999, 3])));

        // A later batch gets the same check as the first.
        nearest[^1] = double.MaxValue;
        Assert.Throws<OverflowException>(() => model.PredictLabels(Column(nearest)));
    }

    [Fact]
    public void FeaturesAreCheckedBeforeMemoryIsAllocated()
    {
        // One value stands for every row, which is more rows than an array of labels can hold.
        var model = new DistanceModel(new ClassLabels("A", "B"), [0, 1]);
        var features = Tensor.Create([double.PositiveInfinity], [int.MaxValue, 1], [0, 0]);
        Assert.Throws<ArgumentException>("features", () => model.PredictLabels(features));
        Assert.Throws<ArgumentException>("features", () => model.PredictProbabilities(features));
    }

    [Fact]
    public void APredictionThatIsNotANumberIsAnError()
    {
        var model = new DistanceClassifier(new("A", "B", "C")).Fit(s_x, s_labels, cancellationToken: Token);

        // Each distance is infinite, so the probabilities are 0 / 0.
        var far = Column([double.MaxValue]);
        Assert.Throws<OverflowException>(() => model.PredictProbabilities(far));
        Assert.Throws<OverflowException>(() => model.PredictLabels(far));
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);
}
