// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.MachineLearning.Bayesian;

public sealed class PosteriorBatchTests
{
    [Fact]
    public void OnlyAveragesOverMultipleRowsNeedStorageForRoundingRemainders()
    {
        const double Left = 9_007_199_254_740_994;
        string[] names = ["a", "b", "c", "d", "e", "f", "g", "h"];
        var terms = Formula.Intercept + Formula.Continuous<double>(names[0]);
        foreach (var name in names[1..])
        {
            terms += Formula.Continuous<double>(name);
        }

        ReadOnlyDataFrame rows =
        [
            .. names.Select(name => ReadOnlySeries.Create([Left, Left + 2], name: name)),
            ReadOnlySeries.Create([1d, 2], name: "y"),
        ];
        var spec = Formula.Gaussian("y").On(terms).Bind(rows);
        var beta = Tensor.Create<double>([0, 1, 0, 0, 0, 0, 0, 0, 0], [1, 1, 9]);
        PosteriorShapResult Explain(int references, int bytes) => PosteriorShap.ExactFromCoefficients(
            spec, beta, rows.SliceRows(0, references), rows, PredictionScale.Mean,
            limits: new ShapLimits { MaxBytes = bytes }, cancellationToken: TestContext.Current.CancellationToken);

        // Six KiB covers the 256 means, the 64 contribution totals and the other buffers.
        // With two reference rows the remainders need another 2 KiB.
        Assert.Equal(2, Explain(1, 6144).Values[0, 0, 1, 0], 1e-14);
        Assert.Throws<NotSupportedException>(() => Explain(2, 6144));
        var result = Explain(2, 8192);
        Assert.Equal(1, result.Values[0, 0, 1, 0], 1e-14);
        for (var input = 1; input < names.Length; input++)
        {
            Assert.Equal(0, result.Values[0, 0, 1, input], 1e-14);
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void MissingValuesIdentifyTheOriginalTableAndRow(int batch)
    {
        var x = Series.Create([0d, 1, 2], name: "x");
        var y = Series.Create([1d, 2, 3], name: "y");
        var spec = Gaussian(y).On(Intercept + x);
        var beta = Tensor.Create<double>([0, 1], [1, 1, 2]);
        ReadOnlyDataFrame good = [ReadOnlySeries.Create([1d], name: "x")];
        ReadOnlyDataFrame missing = [ReadOnlySeries.Create([1d, 2, 3, double.NaN], name: "x")];
        void Explain(ReadOnlyDataFrame reference, ReadOnlyDataFrame rows) =>
            PosteriorShap.ExactFromCoefficients(spec, beta, reference, rows, PredictionScale.Mean,
                limits: new ShapLimits { MaxBatchRows = batch }, cancellationToken: TestContext.Current.CancellationToken);

        var referenceError = Assert.Throws<ArgumentException>("reference", () => Explain(missing, good));
        var queryError = Assert.Throws<ArgumentException>("rows", () => Explain(good, missing));
        Assert.Contains("Missing 'x' at row 3.", referenceError.Message, StringComparison.Ordinal);
        Assert.Contains("Missing 'x' at row 3.", queryError.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    public void AContributionCanBeSmallerThanTheSpacingBetweenPredictions(int batch)
    {
        var x = Series.Create([0d, 1, 2], name: "x");
        var y = Series.Create([1d, 2, 3], name: "y");
        var spec = Gaussian(y).On(Intercept + x);
        var beta = Tensor.Create<double>([0, 1, 0, -1, 0, 1], [1, 3, 2]);
        // At 2^53 the spacing is two. The exact reference mean falls halfway between the two queries.
        const double Left = 9_007_199_254_740_994;
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([Left, Left + 2], name: "x")];
        var result = PosteriorShap.ExactFromCoefficients(spec, beta, rows, rows, PredictionScale.Mean,
            limits: new ShapLimits { MaxBatchRows = batch }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(-1, result.Values[0, 0, 0, 0]);
        Assert.Equal(1, result.Values[0, 0, 1, 0]);
        Assert.Equal(-1, result.Values[0, 1, 1, 0]);
        Assert.Equal(2.0 / 3, result.SummarizeContribution(1, 0).ProbabilityPositive);
    }
}
