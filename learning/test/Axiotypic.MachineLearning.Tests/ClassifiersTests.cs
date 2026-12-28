// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public sealed class ClassifiersTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OnePositiveRowInFourGivesAProbabilityOfAQuarter()
    {
        double[] y = [0, 0, 1, 0];
        var plan = Classifiers.PositiveShare();
        var dense = plan.Fit(Column([1, 2, 3, 4]), y, cancellationToken: Token);
        var sparse = plan.Fit(Sparse([1, 0, 0, 4]), y, cancellationToken: Token);
        Assert.Equal(new LabelRule(1, 0, 0.5, true), dense.LabelRule);
        foreach (var model in new[] { dense, sparse })
        {
            // The odds are 1 to 3, and ln 3 = 1.0986122886681098.
            Assert.Equal(0.25, model.PositiveShare);
            Assert.Equal(1, model.FeatureCount);
            Assert.Equal([0.25, 0.25], model.PredictProbabilities(Column([5, -6])));
            Assert.Equal([0.25, 0.25], model.PredictProbabilities(Sparse([5, 0])));
            Assert.Equal(-1.0986122886681098, Assert.Single(model.PredictLogOdds(Column([5]))), 1e-15);
            Assert.Equal(-1.0986122886681098, Assert.Single(model.PredictLogOdds(Sparse([5]))), 1e-15);
            Assert.Equal([0, 0], model.PredictLabels(Column([5, -6])));
            Assert.Equal([0, 0], model.PredictLabels(Sparse([5, 0])));
            Assert.Empty(model.PredictProbabilities(Tensor.Create<double>([], [0, 1])));
        }
    }

    [Fact]
    public void TheBrierScoreUsesTheEventThatTheClassifierPredicts()
    {
        var ages = Tensor.Create<int>([5, 6, 7, 8], [4, 1]);
        double[] passed = [0, 0, 0, 1];
        var rule = new LabelRule(positiveLabel: 0, negativeLabel: 1);
        var model = Classifiers.PositiveShare(rule).FitNumeric(ages, passed, cancellationToken: Token);
        var probabilities = model.PredictProbabilities(ages);
        var observed = model.LabelRule.EncodeTargets(passed);

        Assert.Equal([1, 1, 1, 0], observed);
        Assert.Equal([0, 0, 0, 1], passed);
        Assert.Equal([0.75, 0.75, 0.75, 0.75], probabilities);
        Assert.Equal(0.1875, Metrics.BrierScore(observed, probabilities));
        Assert.Equal(0.4375, Metrics.BrierScore(passed, probabilities));
        Assert.Equal(0.75, Metrics.Rank(observed, probabilities).AveragePrecision);
        Assert.Equal([1, 1], rule.EncodeTargets([0, 0]));
        Assert.Empty(rule.EncodeTargets([]));
    }

    [Fact]
    public void ExchangingTheLabelsTurnsEachProbabilityIntoOneMinusIt()
    {
        double[] y = [2, 2, 7, 2];
        var x = Column([1, 2, 3, 4]);
        var model = Classifiers.PositiveShare(new(positiveLabel: 7, negativeLabel: 2)).Fit(x, y, cancellationToken: Token);
        var exchanged = Classifiers.PositiveShare(new(positiveLabel: 2, negativeLabel: 7)).Fit(x, y, cancellationToken: Token);
        Assert.Equal([0.25], model.PredictProbabilities(Column([0])));
        Assert.Equal([0.75], exchanged.PredictProbabilities(Column([0])));
        Assert.Equal(-model.PredictLogOdds(Column([0]))[0], exchanged.PredictLogOdds(Column([0]))[0]);

        // Both say that a row with the label 2 is more likely.
        Assert.Equal([2], model.PredictLabels(Column([0])));
        Assert.Equal([2], exchanged.PredictLabels(Column([0])));
    }

    [Theory]
    [InlineData(1, 3, -1.0986122886681098)]
    [InlineData(3, 1, 1.0986122886681098)]
    [InlineData(4, 3, 0.28768207245178093)]
    [InlineData(5, 5, 0)]
    [InlineData(500_001, 500_000, 1.9999980000026667e-6)]
    [InlineData(1, 2_000_000_000, -21.416413017506358)]
    public void TheLogOddsOfTwoCountsKeepTheirDigits(int positive, int negative, double expected)
    {
        // The last ratio but one rounds in its sixteenth digit, which its logarithm would turn into an error in the eleventh.
        Assert.Equal(expected, LogOdds.FromCounts(positive, negative), 4e-16 * Math.Abs(expected));
        Assert.Equal(-LogOdds.FromCounts(positive, negative), LogOdds.FromCounts(negative, positive));
    }

    [Fact]
    public void ExtremeLogOddsGiveProbabilitiesOfZeroAndOne()
    {
        double[] logOdds = [-1000, 1000, double.NegativeInfinity, double.PositiveInfinity, 0, -1, 30];
        var model = new GivenLogOdds(logOdds);
        var x = Column(new double[logOdds.Length]);
        Assert.Equal(logOdds, model.PredictLogOdds(x));
        var probabilities = model.PredictProbabilities(x);
        Assert.Equal([0, 1, 0, 1, 0.5], probabilities.AsSpan(0, 5));
        Assert.Equal(0.2689414213699951, probabilities[5], 1e-16);
        Assert.Equal(1 - 9.357622968839299e-14, probabilities[6], 2e-16);

        // By default a tie at the threshold gives the positive label.
        Assert.Equal([0, 1, 0, 1, 1, 0, 1], model.PredictLabels(x));
    }

    [Fact]
    public void EveryRowOfALongBatchGetsItsOwnProbability()
    {
        double[] logOdds = [.. Enumerable.Range(0, 1000).Select(row => row % 97 == 0 ? -1000 : (row - 500) / 16.0)];
        var probabilities = new GivenLogOdds(logOdds).PredictProbabilities(Column(new double[logOdds.Length]));
        for (var row = 0; row < logOdds.Length; row++)
        {
            Assert.Equal(1 / (1 + Math.Exp(-logOdds[row])), probabilities[row], 1e-15);
        }
    }

    [Theory]
    [InlineData(0.25, true, 1)]
    [InlineData(0.25, false, 0)]
    [InlineData(0.2, false, 1)]
    [InlineData(0.3, true, 0)]
    [InlineData(0, false, 1)]
    [InlineData(1, true, 0)]
    public void TheThresholdAndTheTieDecideTheLabel(double threshold, bool tieIsPositive, double expected)
    {
        var rule = new LabelRule(threshold: threshold, tieIsPositive: tieIsPositive);
        var model = Classifiers.PositiveShare(rule).Fit(Column([1, 2, 3, 4]), [1, 0, 0, 0], cancellationToken: Token);
        Assert.Equal([expected], model.PredictLabels(Column([0])));
        Assert.Equal([expected], model.PredictLabels(Sparse([0])));
        var output = new double[1];
        model.PredictLabelsInto(Sparse([0]), output);
        Assert.Equal([expected], output);
    }

    [Fact]
    public void ALabelRuleRefusesLabelsAndThresholdsThatCannotWork()
    {
        Assert.Throws<ArgumentException>("negativeLabel", () => new LabelRule(1, 1));
        Assert.Throws<ArgumentException>("negativeLabel", () => new LabelRule(0.0, -0.0));
        Assert.Throws<ArgumentException>("positiveLabel", () => new LabelRule(double.NaN));
        Assert.Throws<ArgumentException>("negativeLabel", () => new LabelRule(1, double.NegativeInfinity));
        foreach (var threshold in new[] { -0.1, 1.1, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("threshold", () => new LabelRule(threshold: threshold));
        }

        Assert.NotEqual(new LabelRule(), new LabelRule(tieIsPositive: false));
    }

    [Fact]
    public void TrainingNeedsRowsWithBothLabels()
    {
        var plan = Classifiers.PositiveShare(new(positiveLabel: 2, negativeLabel: 1));
        foreach (var (y, label) in new[] { (new double[] { 2, 2 }, "2"), ([1, 1], "1") })
        {
            Action[] fits =
            [
                () => plan.Fit(Column([1, 2]), y, cancellationToken: Token),
                () => plan.Fit(Sparse([1, 2]), y, cancellationToken: Token),
                () => plan.FitNumeric(Tensor.Create<int>([1, 2], [2, 1]), y, cancellationToken: Token),
            ];
            foreach (var fit in fits)
            {
                var error = Assert.Throws<ArgumentException>("targets", fit);
                Assert.StartsWith($"Every training row has the label {label},", error.Message, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ATargetWithAnotherLabelNamesItsRow(double other)
    {
        var plan = Classifiers.PositiveShare(new(positiveLabel: 2, negativeLabel: 1.25));
        double[] y = [2, 1.25, other];
        var dense = Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2, 3]), y, cancellationToken: Token));
        var sparse = Assert.Throws<ArgumentException>("targets", () => plan.Fit(Sparse([1, 2, 3]), y, cancellationToken: Token));
        var scoring = Assert.Throws<ArgumentException>("targets", () => plan.LabelRule.EncodeTargets(y));
        Assert.StartsWith("Target at row 2 must be 1.25 or 2.", dense.Message, StringComparison.Ordinal);
        Assert.Equal(dense.Message, sparse.Message);
        Assert.Equal(dense.Message, scoring.Message);
    }

    [Fact]
    public void FittingChecksTheFeaturesAndTheOptions()
    {
        var plan = Classifiers.PositiveShare();
        var none = new FitOptions { MaxDegreeOfParallelism = 0 };
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Column([1, double.NaN]), [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Sparse([1, double.NaN]), [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2]), [0, 1, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Sparse([1, 2]), [0, 1, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Column([]), [], cancellationToken: Token));
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => plan.Fit(Column([1, 2]), [0, 1], none, Token));
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => plan.Fit(Sparse([1, 2]), [0, 1], none, Token));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(Column([1, 2]), [0, 1], null, new(true)));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(Sparse([1, 2]), [0, 1], null, new(true)));
    }

    [Fact]
    public void PredictionChecksTheFeaturesAndTheDestination()
    {
        var model = Classifiers.PositiveShare().Fit(Column([1, 2]), [0, 1], cancellationToken: Token);
        var wide = Tensor.Create<double>([1, 2], [1, 2]);
        var wideSparse = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>([1, 2], [1, 2]));
        Func<Tensor<double>, double[]>[] dense = [model.PredictLogOdds, model.PredictProbabilities, model.PredictLabels];
        Func<SparseMatrix<double>, double[]>[] sparse =
            [model.PredictLogOdds, model.PredictProbabilities, model.PredictLabels];
        Assert.All(dense, predict => Assert.Throws<ArgumentException>("features", () => predict(wide)));
        Assert.All(dense, predict => Assert.Throws<ArgumentException>("features", () => predict(Column([double.NaN]))));
        Assert.All(sparse, predict => Assert.Throws<ArgumentException>("features", () => predict(wideSparse)));
        Assert.All(sparse, predict => Assert.Throws<ArgumentException>("features", () => predict(Sparse([double.NaN]))));

        double[] values = [3, 4];
        var x = Column(values);
        Action<double[]>[] writes =
        [
            output => model.PredictLogOddsInto(x.AsReadOnlyTensorSpan(), output),
            output => model.PredictProbabilitiesInto(x.AsReadOnlyTensorSpan(), output),
            output => model.PredictLabelsInto(x.AsReadOnlyTensorSpan(), output),
            output => model.PredictLogOddsInto(Sparse([3, 4]), output),
            output => model.PredictProbabilitiesInto(Sparse([3, 4]), output),
            output => model.PredictLabelsInto(Sparse([3, 4]), output),
        ];
        double[][] expected = [[0, 0], [0.5, 0.5], [1, 1]];
        for (var i = 0; i < writes.Length; i++)
        {
            var output = new double[2];
            writes[i](output);
            Assert.Equal(expected[i % 3], output);
            Assert.Throws<ArgumentException>("destination", () => writes[i](new double[3]));
        }

        Assert.All(writes.Take(3), write => Assert.Throws<ArgumentException>("destination", () => write(values)));
        Assert.Equal([3, 4], values);
    }

    [Fact]
    public void LogOddsThatAreNotANumberRaiseAnError()
    {
        var model = new GivenLogOdds([1, double.NaN]);
        var x = Column([1, 2]);
        Assert.Throws<OverflowException>(() => model.PredictLogOdds(x));
        Assert.Throws<OverflowException>(() => model.PredictProbabilities(x));
        Assert.Throws<OverflowException>(() => model.PredictLabels(x));
    }

    [Fact]
    public void TheClassifierFitsAndPredictsOnTheSameIntegers()
    {
        int[] y = [1, 0, 0, 0];
        var x = Tensor.Create<int>([1, 2, 3, 4], [4, 1]);
        var baseline = Classifiers.PositiveShare().FitNumeric(x, y, cancellationToken: Token);
        Assert.Equal(0.25, baseline.PositiveShare);

        var converted = Column([1, 2, 3, 4]);
        var model = Classifiers.Logistic(1).FitNumeric(x, y, cancellationToken: Token);
        Assert.Equal([1, 0, 0, 0], model.LabelRule.EncodeTargets(y));
        Assert.Equal(model.PredictProbabilities(converted), model.PredictProbabilities(x));
        Assert.Equal(model.PredictLabels(converted), model.PredictLabels(x));
        Assert.Equal(model.PredictLogOdds(converted), model.PredictLogOdds(x));

        float[] padded = [1, float.NaN, 2, float.NaN, 3, float.NaN, 4, float.NaN];
        var strided = new ReadOnlyTensorSpan<float>(padded, [4, 1], [2, 0]);
        var output = new double[4];
        model.PredictProbabilitiesInto(strided, output);
        Assert.Equal(model.PredictProbabilities(converted), output);
        model.PredictLabelsInto(strided, output);
        Assert.Equal(model.PredictLabels(converted), output);
        model.PredictLogOddsInto(strided, output);
        Assert.Equal(model.PredictLogOdds(converted), output);
    }

    [Fact]
    public void InvalidNumericFeaturesLeaveTheDestinationUntouched()
    {
        IBinaryClassificationModel model = Classifiers.PositiveShare().Fit(Column([1, 2]), [1, 0], cancellationToken: Token);
        var invalid = Tensor.Create<float>([1, float.PositiveInfinity], [2, 1]);
        double[] output = [8, 9];
        var error = Assert.Throws<ArgumentException>("features",
            () => model.PredictProbabilitiesInto(invalid.AsReadOnlyTensorSpan(), output));
        Assert.Contains("row 1, column 0", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("features", () => model.PredictLabels(Tensor.Create<int>([1, 2], [1, 2])));
        Assert.Throws<ArgumentException>("destination",
            () => model.PredictLogOddsInto(Tensor.Create<int>([1], [1, 1]).AsReadOnlyTensorSpan(), output));
        Assert.Equal([8, 9], output);
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static SparseMatrix<double> Sparse(double[] values) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(values, [values.Length, 1]));

    // Gives these log odds whatever the features are.
    private sealed class GivenLogOdds(double[] logOdds) : BinaryClassificationModel(1, new LabelRule())
    {
        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
            logOdds.CopyTo(destination);
    }
}
