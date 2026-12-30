// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class MulticlassClassifierTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheBaselineGivesEveryRowTheTrainingShares()
    {
        var x = Column(1, 2, 3, 4);
        var plan = Classifiers.ClassShares(s_classes);
        var model = plan.Fit(x, ["A", "A", "B", "C"], cancellationToken: Token);
        Assert.Equal([0.5, 0.25, 0.25], model.Shares);
        Assert.Equal(1, model.FeatureCount);
        Assert.Same(s_classes, plan.Classes);
        Assert.Same(s_classes, model.Classes);
        Assert.False(model.AcceptsMissingFeatures);

        var probabilities = model.PredictProbabilities(Column(5, -6));
        Assert.Equal([2, 3], probabilities.Lengths);
        Assert.Equal([0.5, 0.25, 0.25, 0.5, 0.25, 0.25], Values(probabilities));
        var output = new double[6];
        model.PredictProbabilitiesInto(Column(5, -6), output);
        Assert.Equal([0.5, 0.25, 0.25, 0.5, 0.25, 0.25], output);
        Assert.Equal(["A", "A"], model.PredictLabels(Column(5, -6)));
    }

    [Fact]
    public void TheColumnsFollowTheDeclaredOrder()
    {
        string[] y = ["A", "A", "B", "C", "C", "A", "C"];
        var x = Column(1, 2, 3, 4, 5, 6, 7);
        var model = Classifiers.ClassShares(new("C", "B", "A")).Fit(x, y, cancellationToken: Token);
        Assert.Equal([3.0 / 7, 1.0 / 7, 3.0 / 7], model.Shares);

        // A and C are equally common. The class declared first wins.
        Assert.Equal(["C"], model.PredictLabels(Column(0)));
        Assert.Equal(["A"], Classifiers.ClassShares(s_classes).Fit(x, y, cancellationToken: Token).PredictLabels(Column(0)));
    }

    [Fact]
    public void ARareClassKeepsItsShare()
    {
        string[] y = [.. Enumerable.Repeat("A", 9_999), "C", .. Enumerable.Repeat("B", 10_000)];
        var x = Column([.. Enumerable.Range(0, y.Length).Select(row => (double)row)]);
        var model = Classifiers.ClassShares(s_classes).Fit(x, y, cancellationToken: Token);
        Assert.Equal([9_999 / 20_000.0, 0.5, 1 / 20_000.0], model.Shares);
        Assert.Equal(["B"], model.PredictLabels(Column(0)));
    }

    [Fact]
    public void AWeightActsAsThatManyCopiesOfTheRow()
    {
        var plan = Classifiers.ClassShares(s_classes);
        string[] y = ["A", "B", "C", "A", "B"];
        var weighted = plan.FitWeighted(Column(1, 2, 3, 4, 5), y, [1, 2, 3, 1, 0], cancellationToken: Token);
        var copies = plan.Fit(Column(1, 2, 2, 3, 3, 3, 4), ["A", "B", "B", "C", "C", "C", "A"], cancellationToken: Token);
        Assert.Equal([2.0 / 7, 2.0 / 7, 3.0 / 7], weighted.Shares);
        Assert.Equal(copies.Shares, weighted.Shares);

        // Weights of 1 give the shares of the rows.
        var ones = plan.FitWeighted(Column(1, 2, 3, 4, 5), y, [1, 1, 1, 1, 1], cancellationToken: Token);
        Assert.Equal([0.4, 0.4, 0.2], ones.Shares);
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(1e-300)]
    [InlineData(double.Epsilon)]
    public void TheUnitOfTheWeightsDoesNotMatter(double unit)
    {
        // The sum of the largest weights is too large for a double, but the shares are not.
        var model = Classifiers.ClassShares(s_classes).FitWeighted(Column(1, 2, 3, 4, 5), ["A", "A", "B", "C", "A"],
            [unit, unit, unit, unit, unit], cancellationToken: Token);
        Assert.Equal([0.6, 0.2, 0.2], model.Shares);
    }

    [Fact]
    public void TheOrderOfTheRowsAndClassesDoesNotChangeAShare()
    {
        // Added one after another, the small weights would be lost beside the large ones, or not, depending on the order.
        string[] y = ["A", "B", "A", "C", "B", "A", "C"];
        double[] weights = [1e16, 1, 3, 0.1, 1e16, 0.7, 1e-3];
        var x = Column(1, 2, 3, 4, 5, 6, 7);
        var expected = Classifiers.ClassShares(s_classes).FitWeighted(x, y, weights, cancellationToken: Token);
        Array.Reverse(y);
        Array.Reverse(weights);
        var reversed = Classifiers.ClassShares(new("C", "A", "B")).FitWeighted(x, y, weights, cancellationToken: Token);
        Assert.Equal([expected.Shares[2], expected.Shares[0], expected.Shares[1]], reversed.Shares);
    }

    [Fact]
    public void AFitNeedsARowOfEveryClass()
    {
        var plan = Classifiers.ClassShares(new("A", "B", "C", "D"));
        var x = Column(1, 2, 3, 4);
        var absent = Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, ["A", "B", "B", "A"], cancellationToken: Token));
        Assert.StartsWith("No training row has the class 'C'.", absent.Message, StringComparison.Ordinal);
        var weightless = Assert.Throws<ArgumentException>("weights",
            () => plan.FitWeighted(x, ["D", "C", "B", "A"], [1, 1, 0, 0], cancellationToken: Token));
        Assert.StartsWith("No training row with positive weight has the class 'A'.", weightless.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingClassCannotAddALineToAMessage()
    {
        var plan = Classifiers.ClassShares(new("A", "B\nC"));
        var absent = Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column(1, 2), ["A", "A"], cancellationToken: Token));
        Assert.StartsWith("No training row has the class 'B\\u000aC'.", absent.Message, StringComparison.Ordinal);
        var weightless = Assert.Throws<ArgumentException>("weights",
            () => plan.FitWeighted(Column(1, 2), ["A", "B\nC"], [1, 0], cancellationToken: Token));
        Assert.StartsWith("No training row with positive weight has the class 'B\\u000aC'.", weightless.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TrainingRefusesInvalidInputs()
    {
        var plan = Classifiers.ClassShares(s_classes);
        var x = Column(1, 2, 3);
        string[] y = ["A", "B", "C"];
        double[] weights = [1, 1, 1];
        Assert.Throws<ArgumentNullException>("classes", () => Classifiers.ClassShares(null!));
        Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!, y, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets", () => plan.Fit(x, null!, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("features", () => plan.FitWeighted(null!, y, weights, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets", () => plan.FitWeighted(x, null!, weights, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("weights", () => plan.FitWeighted(x, y, null!, cancellationToken: Token));

        foreach (var (features, targets, parameter) in new (Tensor<double>, string[], string)[]
        {
            (x, ["A", "B"], "targets"),
            (x, ["A", "B", "D"], "targets"),
            (x, ["A", "B", null!], "targets"),
            (Column(1, double.NaN, 3), y, "features"),
            (Column(1, 2, double.PositiveInfinity), y, "features"),
            (Tensor.Create<double>([], [0, 1]), [], "features"),
            (Tensor.Create<double>([], [3, 0]), y, "features"),
            (Tensor.Create<double>([1, 2, 3], [3]), y, "features"),
        })
        {
            Assert.Throws<ArgumentException>(parameter, () => plan.Fit(features, targets, cancellationToken: Token));
            Assert.Throws<ArgumentException>(parameter,
                () => plan.FitWeighted(features, targets, [.. targets.Select(_ => 1.0)], cancellationToken: Token));
        }

        // A row with no weight still has to be valid.
        Assert.Throws<ArgumentException>("targets", () => plan.FitWeighted(Column(1, 2, 3, 4), ["A", "B", "C", "D"], [1, 1, 1, 0],
            cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.FitWeighted(Column(1, 2, 3, double.NaN), ["A", "B", "C", "A"],
            [1, 1, 1, 0], cancellationToken: Token));
        foreach (var bad in new double[][] { [1, 1], [1, 1, -1], [1, 1, double.NaN], [0, 0, 0] })
        {
            Assert.Throws<ArgumentException>("weights", () => plan.FitWeighted(x, y, bad, cancellationToken: Token));
        }
    }

    [Fact]
    public void ACanceledFitStops()
    {
        var plan = Classifiers.ClassShares(s_classes);
        var canceled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => plan.Fit(Column(1, 2, 3), ["A", "B", "C"], cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(
            () => plan.FitWeighted(Column(1, 2, 3), ["A", "B", "C"], [1, 1, 2], cancellationToken: canceled));

        // The base also checks after a fit that does not look at the token itself.
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var late = new RecordingClassifier(s_classes, onFit: source.Cancel);
        Assert.Throws<OperationCanceledException>(
            () => late.Fit(Column(1, 2, 3), ["A", "B", "C"], cancellationToken: source.Token));
    }

    [Fact]
    public void PredictionChecksTheFeaturesAndTheBuffer()
    {
        var model = Classifiers.ClassShares(s_classes).Fit(Column(1, 2, 3), ["A", "B", "C"], cancellationToken: Token);
        foreach (var features in new[] { Tensor.Create<double>([1, 2], [1, 2]), Column(double.NaN), Tensor.Create<double>([1], [1]) })
        {
            Assert.Throws<ArgumentException>("features", () => model.PredictProbabilities(features));
            Assert.Throws<ArgumentException>("features", () => model.PredictLabels(features));
            Assert.Throws<ArgumentException>("features", () => model.PredictProbabilitiesInto(features, new double[3]));
        }

        Assert.Throws<ArgumentNullException>("features", () => model.PredictProbabilities(null!));
        Assert.Throws<ArgumentNullException>("features", () => model.PredictLabels(null!));
        Assert.Throws<ArgumentException>("destination", () => model.PredictProbabilitiesInto(Column(1, 2), new double[5]));
        Assert.Throws<ArgumentException>("destination", () => model.PredictProbabilitiesInto(Column(1, 2), new double[2]));
        double[] shared = [1, 2, 3, 4];
        Assert.Throws<ArgumentException>("destination",
            () => model.PredictProbabilitiesInto(Tensor.Create(shared, 0, [1, 1], []), shared.AsSpan(0, 3)));
        Assert.Equal([1, 2, 3, 4], shared);

        // The number of probabilities is too large for an int, and so for any buffer.
        var many = new GivenColumn(new(Enumerable.Range(0, 1024).Select(i => $"class {i}")));
        Assert.Throws<ArgumentException>("destination",
            () => many.PredictProbabilitiesInto(Column(new double[1 << 21]), new double[1]));
    }

    [Fact]
    public void LabelsArePickedForABatchOfRowsAtATime()
    {
        // All the probabilities at once would need 1,600 KB.
        var classes = new ClassLabels(Enumerable.Range(0, 1024).Select(i => $"class {i}"));
        double[] columns = [.. Enumerable.Range(0, 200).Select(row => (double)(row * 37 % 1024))];
        var model = new GivenColumn(classes);
        string[] expected = [.. columns.Select(column => $"class {column}")];
        Assert.Equal(expected, model.PredictLabels(Column(columns)));
        Assert.InRange(model.LargestBatch, 1, 1 << 16);
        Assert.Equal(expected, classes.PickLabels(model.PredictProbabilities(Column(columns))));

        // A row with more classes than a batch holds values still gets a label, and an error names the row of the input.
        var wide = new GivenColumn(new(Enumerable.Range(0, 70_000).Select(i => $"class {i}")));
        Assert.Equal(["class 69999", "class 3"], wide.PredictLabels(Column(69_999, 3)));
        columns[150] = -1;
        var error = Assert.Throws<InvalidOperationException>(() => model.PredictLabels(Column(columns)));
        Assert.StartsWith("The model gave row 150 values", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFittedModelMustHaveTheClassesOfItsPlan()
    {
        var plan = new RecordingClassifier(s_classes, modelClasses: new("C", "B", "A"), acceptsWeights: true);
        foreach (var fit in new Action[]
        {
            () => plan.Fit(Column(1, 2, 3), ["A", "B", "C"], cancellationToken: Token),
            () => plan.FitWeighted(Column(1, 2, 3), ["A", "B", "C"], [1, 1, 1], cancellationToken: Token),
            () => plan.FitWeighted(Column(1, 2, 3), ["A", "B", "C"], [1, 2, 1], cancellationToken: Token),
        })
        {
            var error = Assert.ThrowsAny<InvalidOperationException>(fit);
            Assert.StartsWith("The fitted model does not have the classes of its plan", error.Message, StringComparison.Ordinal);
        }

        // An equal list is enough.
        var equal = new RecordingClassifier(s_classes, modelClasses: new("A", "B", "C"));
        Assert.Equal(s_classes, equal.Fit(Column(1, 2, 3), ["A", "B", "C"], cancellationToken: Token).Classes);
    }

    [Fact]
    public void AnEmptyBatchGivesNoRows()
    {
        var model = Classifiers.ClassShares(s_classes).Fit(Column(1, 2, 3), ["A", "B", "C"], cancellationToken: Token);
        var none = Tensor.Create<double>([], [0, 1]);
        Assert.Equal([0, 3], model.PredictProbabilities(none).Lengths);
        Assert.Empty(model.PredictLabels(none));
        model.PredictProbabilitiesInto(none, []);
    }

    [Fact]
    public void AClassifierOfYourOwnGetsTheColumnOfEachLabel()
    {
        var plan = new RecordingClassifier(new("C", "A", "B"));
        var model = plan.Fit(Column(1, 2, 3, 4), ["B", "A", "C", "A"], new() { Seed = 7 }, Token);
        Assert.Equal([2, 1, 0, 1], plan.Targets);
        Assert.Equal(7UL, plan.Seed);
        Assert.Equal(["B", "C"], model.PredictLabels(Column(2, 0)));

        // It has not said that it accepts weights.
        IWeightedMulticlassClassifier<GivenColumn> weighted = plan;
        Assert.False(weighted.AcceptsWeights);
        var error = Assert.Throws<NotSupportedException>(
            () => weighted.FitWeighted(Column(1, 2, 3), ["A", "B", "C"], [1, 1, 1], cancellationToken: Token));
        Assert.Contains(nameof(RecordingClassifier), error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValuesThatAreNotProbabilitiesAreAFaultOfTheModel()
    {
        // The feature picks the column with probability 1. Column 3 does not exist, so row 1 holds zeros.
        var model = new GivenColumn(s_classes);
        foreach (var predict in new Action<Tensor<double>>[]
        {
            x => model.PredictProbabilities(x),
            x => model.PredictLabels(x),
            x => model.PredictProbabilitiesInto(x, new double[6]),
        })
        {
            var error = Assert.Throws<InvalidOperationException>(() => predict(Column(0, 3)));
            Assert.StartsWith("The model gave row 1 values that are not probabilities", error.Message, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentNullException>("classes", () => new GivenColumn(null!));
        Assert.Throws<ArgumentNullException>("classes", () => new RecordingClassifier(null!));
    }

    [Fact]
    public void PredictingIntoABufferAllocatesNothing()
    {
        var model = Classifiers.ClassShares(s_classes).Fit(Column(1, 2, 3), ["A", "B", "C"], cancellationToken: Token);
        var x = Column(new double[100]);
        var output = new double[300];
        model.PredictProbabilitiesInto(x, output);
        var view = x.AsReadOnlyTensorSpan();
        var before = AllocationCounter.Start();
        model.PredictProbabilitiesInto(view, output);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static double[] Values(Tensor<double> matrix)
    {
        var values = new double[matrix.FlattenedLength];
        matrix.FlattenTo(values);
        return values;
    }

    // Records what the base passes on.
    private sealed class RecordingClassifier(ClassLabels classes, Action? onFit = null, ClassLabels? modelClasses = null,
        bool acceptsWeights = false) : MulticlassClassifier<GivenColumn>(classes)
    {
        public override bool AcceptsWeights => acceptsWeights;

        public int[] Targets { get; private set; } = [];

        public ulong? Seed { get; private set; }

        protected override GivenColumn FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            Targets = targets.ToArray();
            Seed = options.Seed;
            onFit?.Invoke();
            return new(modelClasses ?? Classes);
        }

        protected override GivenColumn FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
            ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken) =>
            FitCore(features, targets, options, cancellationToken);
    }

    // Gives probability 1 to the column that the feature names.
    private sealed class GivenColumn(ClassLabels classes) : MulticlassClassificationModel(1, classes)
    {
        // The most values that one call had to write.
        public int LargestBatch { get; private set; }

        protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            LargestBatch = Math.Max(LargestBatch, destination.Length);
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = features[i / Classes.Count, 0] == i % Classes.Count ? 1 : 0;
            }
        }
    }
}
