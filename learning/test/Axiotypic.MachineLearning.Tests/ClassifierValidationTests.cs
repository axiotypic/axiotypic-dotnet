// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

// ValidationTests covers what does not depend on the kind of plan, such as which failure a run reports.
public sealed class ClassifierValidationTests
{
    private static readonly double[] s_x = [1, 2, 3, 4, 5, 6];
    private static readonly string[] s_documents = ["word", "word", "word", "word", "word", "word"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(2, 7)]
    public void DirectScoringAgreesWithEachHeldOutFold(double positive, double negative)
    {
        double[] y = [positive, negative, negative, negative, positive, positive, negative, negative];
        var plan = Classifiers.PositiveShare(new(positive, negative));
        var x = Column([1, 2, 3, 4, 5, 6, 7, 8]);
        var split = Splits.FromAssignments([0, 0, 0, 0, 1, 1, 1, 1]);
        var observed = plan.LabelRule.EncodeTargets(y);
        RegressionMetric[] metrics = [Metrics.BrierScore, Metrics.LogLoss, Metrics.AreaUnderRocCurve, Metrics.AveragePrecision];
        foreach (var metric in metrics)
        {
            var report = Validation.CrossValidate(plan, x, y, split, metric, cancellationToken: Token);
            var probabilities = report.Predictions.ToArray();
            Assert.Equal([0.5, 0.5, 0.5, 0.5, 0.25, 0.25, 0.25, 0.25], probabilities);
            Assert.Equal(metric(observed.AsSpan(0, 4), probabilities.AsSpan(0, 4)), report.FoldScores[0]);
            Assert.Equal(metric(observed.AsSpan(4), probabilities.AsSpan(4)), report.FoldScores[1]);
            Assert.Equal(metric(observed, probabilities), report.PooledScore);
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(-1, 1)]
    public void HeldOutRowsGetTheShareOfPositiveTrainingRows(double positive, double negative)
    {
        double[] y = [positive, negative, negative, positive, negative, positive];
        var plan = Classifiers.PositiveShare(new(positive, negative));

        // Fold 0 trains on rows 2 to 5, with two positive rows in four. Fold 1 trains on rows 0, 1, 4 and 5, with two in
        // four. The last two rows are only trained on.
        var even = Splits.FromAssignments([0, 0, 1, 1, -1, -1]);

        // Fold 0 trains on two positive rows in five, and fold 1 on three in four.
        var uneven = Splits.FromAssignments([0, 1, 1, -1, -1, -1]);
        foreach (var report in new[]
        {
            Validation.CrossValidate(plan, Column(s_x), y, uneven, cancellationToken: Token),
            Validation.CrossValidate(plan, Sparse(s_x), y, uneven, cancellationToken: Token),
        })
        {
            Assert.Equal([0.4, 0.75, 0.75, double.NaN, double.NaN, double.NaN], report.Predictions);

            // The errors are 1 − 0.4 for the positive row, and 0.75 for each of the others.
            Assert.Equal(0.6, report.FoldScores[0], 1e-15);
            Assert.Equal(0.75, report.FoldScores[1], 1e-15);
            Assert.Equal(Math.Sqrt((0.36 + 0.5625 + 0.5625) / 3), report.PooledScore, 1e-15);
        }

        Assert.Equal([0.5, 0.5, 0.5, 0.5, double.NaN, double.NaN],
            Validation.CrossValidate(plan, Column(s_x), y, even, cancellationToken: Token).Predictions);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EachFitGetsItsOwnRowsWithTheirLabels(int workers)
    {
        // The midpoint of the two class means is learned from the training rows, and the log odds are the distance to it.
        double[] y = [7, 5, 5, 7, 7, 5];
        var plan = new MidpointClassifier(new(positiveLabel: 7, negativeLabel: 5));
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers };
        var scored = new ConcurrentBag<double[]>();
        var report = Validation.CrossValidate(plan, Column(s_x), y, Splits.KFold(3, shuffle: false), Score, options, Token);

        // Without rows 0 and 1, the means are 4.5 and 4.5. Without rows 2 and 3, they are 3 and 4. Without the last two rows,
        // they are 2.5 and 2.5.
        double[] logOdds = [1 - 4.5, 2 - 4.5, 3 - 3.5, 4 - 3.5, 5 - 2.5, 6 - 2.5];
        for (var row = 0; row < y.Length; row++)
        {
            Assert.Equal(1 / (1 + Math.Exp(-logOdds[row])), report.Predictions[row], 1e-15);
        }

        // The metric gets 1 for the label 7 and 0 for the label 5.
        Assert.Equal([[0, 1], [1, 0], [1, 0], [1, 0, 0, 1, 1, 0]],
            scored.OrderBy(targets => targets.Length).ThenBy(targets => targets[0]));

        double Score(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        {
            scored.Add(targets.ToArray());
            return Metrics.MeanAbsoluteError(targets, predictions);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AFoldThatTrainsOnOneLabelIsNamedBeforeAnyFit(int workers)
    {
        // Folds 1 and 2 hold out all rows with the label 1 between them, but only fold 1 leaves none of them.
        double[] y = [0, 0, 1, 1, 0, 0];
        var plan = new MidpointClassifier(new());
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var split = Splits.KFold(3, shuffle: false);
        var dense = Assert.Throws<ArgumentException>("split",
            () => Validation.CrossValidate(plan, Column(s_x), y, split, options, Token));
        var sparse = Assert.Throws<ArgumentException>("split",
            () => Validation.CrossValidate(Classifiers.PositiveShare(), Sparse(s_x), y, split, options, Token));
        Assert.StartsWith("Every row that fold 1 trains on has the label 0,", dense.Message, StringComparison.Ordinal);
        Assert.Equal(dense.Message, sparse.Message);
        Assert.Equal(0, plan.Fits);

        // The same rows work if every fold gets both labels.
        var report = Validation.CrossValidate(plan, Column(s_x), y, Splits.StratifiedKFold(2, y), options, Token);
        Assert.Equal(2, plan.Fits);
        Assert.All(report.Predictions, probability => Assert.InRange(probability, 0, 1));
    }

    [Fact]
    public void AHeldOutFoldCanHaveOneLabel()
    {
        var report = Validation.CrossValidate(Classifiers.PositiveShare(), Column(s_x), [1, 1, 0, 0, 1, 0],
            Splits.KFold(3, shuffle: false), Metrics.MeanAbsoluteError, cancellationToken: Token);
        Assert.Equal([0.25, 0.25, 0.75, 0.75, 0.5, 0.5], report.Predictions);
        Assert.Equal([0.75, 0.75, 0.5], report.FoldScores);
    }

    [Fact]
    public void ExchangingTheLabelsTurnsEachProbabilityIntoOneMinusIt()
    {
        double[] y = [1, 0, 0, 1, 0, 0];
        var options = new FitOptions { Seed = 42 };
        var split = Splits.StratifiedKFold(2, y);
        var report = Validation.CrossValidate(Classifiers.PositiveShare(), Column(s_x), y, split, options, Token);
        var exchanged = Validation.CrossValidate(Classifiers.PositiveShare(new(0, 1)), Column(s_x), y, split, options, Token);
        Assert.Equal(report.FoldAssignments, exchanged.FoldAssignments);

        // Rounding the two shares and the subtraction can add up to 1.4e-16.
        Assert.All(report.Predictions.Zip(exchanged.Predictions), pair => Assert.Equal(1 - pair.First, pair.Second, 2e-16));
        Assert.Equal(report.PooledScore, exchanged.PooledScore, 1e-15);
    }

    [Theory]
    [InlineData(1.01)]
    [InlineData(-0.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void InvalidProbabilitiesNameTheFoldAndSourceRow(double probability)
    {
        var split = Splits.FromAssignments([-1, -1, 0, -1, -1, 0]);
        double[] y = [0, 1, 0, 0, 1, 1];
        var plan = new TestClassifier(invalid: probability);
        var text = TextPipeline.Start(Transforms.CountWords()).Then(plan);
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
        var weighted = scores.WithWeights([1, 2, 1, 1, 1, 1]);
        Check(() => Validation.CrossValidate(plan, Column(s_x), y, split, cancellationToken: Token));
        Check(() => Validation.CrossValidate(weighted, plan, Sparse(s_x), y, split, cancellationToken: Token));
        Check(() => Validation.CrossValidate(text, scores, s_documents, y, split, cancellationToken: Token));

        static void Check(Action validate)
        {
            var error = Assert.Throws<InvalidOperationException>(validate);
            Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
            Assert.Contains("row 5", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnOverflowWhileComputingLogOddsKeepsTheOriginalException()
    {
        double[] y = [0, 0, 0, 1, 1, 1];
        var split = Splits.FromAssignments([-1, -1, -1, -1, 0, 0]);
        var error = new OverflowException("Cannot compute the second log odds.");
        var plan = new TestClassifier { PredictionError = error };
        Assert.Same(error, Assert.Throws<OverflowException>(() =>
            Validation.CrossValidate(plan, Column(s_x), y, split, cancellationToken: Token)));
    }

    [Fact]
    public void TrainingProbabilitiesAreCheckedOnlyWhenRequested()
    {
        var split = Splits.FromAssignments([-1, -1, 0, -1, -1, 0]);
        double[] y = [0, 1, 0, 0, 1, 1];
        var plan = new TestClassifier(invalid: 1.01, invalidLength: 4);
        var x = Column(s_x);
        var report = Validation.CrossValidate(plan, x, y, split, cancellationToken: Token);
        // Infinite log odds give valid endpoint probabilities.
        Assert.Equal(0, report.Predictions[2]);
        Assert.Equal(1, report.Predictions[5]);

        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError) { IncludeTrainingScores = true };
        var error = Assert.Throws<InvalidOperationException>(() =>
            Validation.CrossValidate(scores, plan, x, y, split, cancellationToken: Token));
        Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 4", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AModelMustKeepThePlansLabelsThresholdAndTieRule()
    {
        double[] y = [0, 1, 0, 0, 1, 1];
        var split = Splits.FromAssignments([-1, -1, 0, -1, -1, 0]);
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
        var weighted = scores.WithWeights([1, 1, 1, 2, 1, 1]);
        foreach (var rule in new[] { new LabelRule(0, 1), new LabelRule(threshold: 0.3), new LabelRule(tieIsPositive: false) })
        {
            var plan = new TestClassifier(fittedRule: rule);
            var text = TextPipeline.Start(Transforms.CountWords()).Then(plan);
            Check(() => Validation.CrossValidate(weighted, plan, Column(s_x), y, split, cancellationToken: Token));
            Check(() => Validation.CrossValidate(plan, Sparse(s_x), y, split, cancellationToken: Token));
            Check(() => Validation.CrossValidate(text, scores, s_documents, y, split, cancellationToken: Token));
        }

        static void Check(Action validate) => Assert.Contains("label rule",
            Assert.Throws<InvalidOperationException>(validate).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ChangingThePlanAndModelTogetherCannotReverseThePositiveLabel()
    {
        double[] y = [0, 0, 0, 1, 1, 1];
        var split = Splits.FromAssignments([-1, -1, -1, -1, 0, 0]);
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
        Check(() => Validation.CrossValidate(Plan(), Column(s_x), y, split, cancellationToken: Token));
        Check(() => Validation.CrossValidate(Plan(), Sparse(s_x), y, split, cancellationToken: Token));
        Check(() => Text().Fit(s_documents, y, cancellationToken: Token));
        Check(() => Validation.CrossValidate(Text(), scores, s_documents, y, split, cancellationToken: Token));

        static TestClassifier Plan() => new(new LabelRule(0, 1)) { ChangePlan = true };
        static TextClassificationPipeline<TestModel> Text() => TextPipeline.Start(Transforms.CountWords()).Then(Plan());
        static void Check(Action validate) => Assert.Contains("label rule",
            Assert.Throws<InvalidOperationException>(validate).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectionChecksTheRuleAgainWhenRefittingOnAllRows(bool changePlan)
    {
        double[] y = [0, 1, 0, 0, 1, 1];
        var split = Splits.FromAssignments([-1, -1, 0, -1, -1, 0]);
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
        var weighted = scores.WithWeights([1, 2, 1, 1, 1, 1]);
        TestClassifier Plan() => new(new LabelRule(0, 1), changeAt: y.Length) { ChangePlan = changePlan };
        var text = TextPipeline.Start(Transforms.CountWords()).Then(Plan());
        Check(() => Validation.SelectBest(weighted, [Plan()], Column(s_x), y, split, cancellationToken: Token));
        Check(() => Validation.SelectBest(weighted, [Plan()], Sparse(s_x), y, split, cancellationToken: Token));
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), 1, 1));
        Check(() => Validation.SelectThreshold(text, s_documents, y, split, search, cancellationToken: Token));

        static void Check(Action select)
        {
            var error = Assert.Throws<InvalidOperationException>(select);
            Assert.Contains("on all rows", error.Message, StringComparison.Ordinal);
            Assert.Contains("label rule", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryFormOfTheCallRunsTheSameFolds()
    {
        double[] y = [1, 0, 0, 1, 0, 1];
        var plan = Classifiers.PositiveShare();
        var split = Splits.KFold(6);
        var (x, sparse) = (Column(s_x), Sparse(s_x));
        CrossValidationResult[] reports =
        [
            Validation.CrossValidate(plan, x, y, split, cancellationToken: Token),
            Validation.CrossValidate(plan, x, y, split, null, Token),
            Validation.CrossValidate(plan, x, y, split, new() { Seed = 42 }, Token),
            Validation.CrossValidate(plan, x, y, split, Metrics.RootMeanSquaredError, cancellationToken: Token),
            Validation.CrossValidate(plan, x, y, split, Metrics.RootMeanSquaredError, null, Token),
            Validation.CrossValidate(plan, x, y, split, Metrics.RootMeanSquaredError, new() { Seed = 42 }, Token),
            Validation.CrossValidate(plan, sparse, y, split, cancellationToken: Token),
            Validation.CrossValidate(plan, sparse, y, split, null, Token),
            Validation.CrossValidate(plan, sparse, y, split, new() { Seed = 42 }, Token),
            Validation.CrossValidate(plan, sparse, y, split, Metrics.RootMeanSquaredError, cancellationToken: Token),
            Validation.CrossValidate(plan, sparse, y, split, Metrics.RootMeanSquaredError, null, Token),
            Validation.CrossValidate(plan, sparse, y, split, Metrics.RootMeanSquaredError, new() { Seed = 42 }, Token),
        ];

        // Each row is held out alone, so the seed does not change its prediction.
        Assert.All(reports, report => Assert.Equal([0.4, 0.6, 0.6, 0.4, 0.6, 0.4], report.Predictions));
        Assert.All(reports, report => Assert.Equal(0.6, report.PooledScore, 1e-15));
        Assert.Equal(42UL, reports[2].Seed);
        Assert.Equal(42UL, reports[^1].Seed);
    }

    [Fact]
    public void AClassifierThatAcceptsMissingFeaturesGetsThem()
    {
        double[] x = [1, double.NaN, 3, 4, 2, 6];
        double[] y = [1, 0, 0, 1, 0, 1];
        var report = Validation.CrossValidate(new MidpointClassifier(new()), Column(x), y, Splits.KFold(6), cancellationToken: Token);
        Assert.Equal(0.5, report.Predictions[1]);
        var error = Assert.Throws<ArgumentException>("features", () =>
            Validation.CrossValidate(Classifiers.PositiveShare(), Column(x), y, Splits.KFold(6), cancellationToken: Token));
        Assert.StartsWith("Feature at row 1, column 0 must be finite.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidArgumentsFailBeforeAFit()
    {
        var plan = new MidpointClassifier(new());
        var constant = Classifiers.PositiveShare();
        var split = Splits.KFold(3);
        double[] y = [1, 0, 0, 1, 0, 1];
        var error = Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(plan, Column(s_x), [1, 1, 1, 1, 1, 1], split, cancellationToken: Token));
        Assert.StartsWith("Every training row has the label 1,", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(constant, Sparse(s_x), [1, 0, 0, 1, 2, 1], split, cancellationToken: Token));
        Assert.StartsWith("Target at row 4 must be 0 or 1.", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(plan, Column(s_x), [1, 0], split, cancellationToken: Token));
        Assert.Throws<ArgumentException>("split",
            () => Validation.CrossValidate(plan, Column(s_x), y, Splits.KFold(7), cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("plan",
            () => Validation.CrossValidate((IBinaryClassifier<MidpointModel>)null!, Column(s_x), y, split,
                cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("metric",
            () => Validation.CrossValidate(constant, Sparse(s_x), y, split, (RegressionMetric)null!,
                cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(
            () => Validation.CrossValidate(plan, Column(s_x), y, split, null, new CancellationToken(true)));
        Assert.Equal(0, plan.Fits);
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static SparseMatrix<double> Sparse(double[] values) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(values, [values.Length, 1]));

    // Break the contract on a chosen fit or prediction, including fits inside a text pipeline.
    private sealed class TestClassifier(LabelRule? fittedRule = null, int changeAt = 0, double? invalid = null,
        int invalidLength = 2) : IWeightedBinaryClassifier<TestModel>, IWeightedSparseBinaryClassifier<TestModel>
    {
        public LabelRule LabelRule { get; private set; } = new();
        internal bool ChangePlan { get; init; }
        internal OverflowException? PredictionError { get; init; }

        public TestModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => Model(targets.Length);

        public TestModel FitWeighted(Tensor<double> features, double[] targets, double[] weights, FitOptions? options = null,
            CancellationToken cancellationToken = default) => Model(targets.Length);

        public TestModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => Model(targets.Length);

        public TestModel FitWeighted(SparseMatrix<double> features, ReadOnlySpan<double> targets, ReadOnlySpan<double> weights,
            FitOptions? options = null, CancellationToken cancellationToken = default) => Model(targets.Length);

        private TestModel Model(int count)
        {
            // The plan can change during a fold and return its original rule until the final fit.
            if (ChangePlan && fittedRule is not null)
            {
                LabelRule = fittedRule;
            }

            var rule = count >= changeAt && fittedRule is not null ? fittedRule : new LabelRule();
            return new TestModel(rule, invalid, invalidLength) { PredictionError = PredictionError };
        }
    }

    private sealed class TestModel(LabelRule rule, double? invalid, int invalidLength) : BinaryClassificationModel(1, rule),
        ISparseBinaryClassificationModel
    {
        internal OverflowException? PredictionError { get; init; }

        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            if (PredictionError is not null)
            {
                destination[0] = -2;
                throw PredictionError;
            }

            destination.Fill(double.NegativeInfinity);
            destination[^1] = double.PositiveInfinity;
        }

        protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            base.PredictProbabilitiesCore(features, destination);
            if (destination.Length == invalidLength && invalid is { } value)
            {
                destination[^1] = value;
            }
        }

        public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination) =>
            PredictProbabilitiesCore(default, destination);

        public double[] PredictProbabilities(SparseMatrix<double> features) => throw new NotSupportedException();
        public double[] PredictLogOdds(SparseMatrix<double> features) => throw new NotSupportedException();
        public double[] PredictLabels(SparseMatrix<double> features) => throw new NotSupportedException();
        public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination) =>
            throw new NotSupportedException();
        public void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination) =>
            throw new NotSupportedException();
    }

    // Gives log odds equal to the distance from the midpoint of the two class means, or zero for a missing feature.
    private sealed class MidpointClassifier(LabelRule rule) : BinaryClassifier<MidpointModel>(rule)
    {
        private int _fits;

        public int Fits => _fits;

        public override bool AcceptsMissingFeatures => true;

        protected override MidpointModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _fits);
            Assert.Equal(1, options.MaxDegreeOfParallelism);
            var sums = new double[2];
            var counts = new int[2];
            for (var row = 0; row < targets.Length; row++)
            {
                if (!double.IsNaN(features[row, 0]))
                {
                    sums[(int)targets[row]] += features[row, 0];
                    counts[(int)targets[row]]++;
                }
            }

            return new(LabelRule, ((sums[0] / counts[0]) + (sums[1] / counts[1])) / 2);
        }
    }

    private sealed class MidpointModel(LabelRule rule, double midpoint) : BinaryClassificationModel(1, rule)
    {
        public override bool AcceptsMissingFeatures => true;

        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var row = 0; row < destination.Length; row++)
            {
                destination[row] = double.IsNaN(features[row, 0]) ? 0 : features[row, 0] - midpoint;
            }
        }
    }
}
