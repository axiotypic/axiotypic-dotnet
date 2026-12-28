// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.Learning.Explainability;

public sealed class ShapContentTests
{
    // The separate calculation adds 40 numbers, so its relative error is below 40 times 1.2e-16, or about 5e-15.
    private const double Tolerance = 1e-12;

    private const int Inputs = 500;

    private static readonly ContentOptions s_allDigits = new() { MaxDigits = null, MaxRows = null };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EachMeanEqualsASeparateCalculationFromTheValues()
    {
        var result = Wide();

        var table = Table(result, s_allDigits);

        Assert.Null(table.Omitted);
        Assert.Equal(["Input", "Mean absolute SHAP value"], table.Columns.Select(column => Text(column.Text)));
        Assert.Equal(Enumerable.Range(0, Inputs), Shown(table).Select(row => row.Input).Order());
        var previous = double.PositiveInfinity;
        foreach (var (input, mean) in Shown(table))
        {
            var sum = 0d;
            for (var row = 0; row < 40; row++)
            {
                sum += Math.Abs(result.Values[row, input]);
            }

            Assert.InRange(mean, sum / 40 * (1 - Tolerance), sum / 40 * (1 + Tolerance));
            Assert.True(mean is > 0 && mean <= previous);
            previous = mean;
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(1)]
    [InlineData(499)]
    [InlineData(500)]
    public void AWideResultShowsItsLargestInputsAndCountsTheRest(int maxRows)
    {
        var result = Wide();

        var table = Table(result, new ContentOptions { MaxDigits = null, MaxRows = maxRows });

        Assert.Equal(Shown(Table(result, s_allDigits))[..maxRows], Shown(table));
        Assert.Equal(maxRows is Inputs ? null : new OmittedRows(maxRows, Inputs - maxRows), table.Omitted);
    }

    [Fact]
    public void TheDefaultTextSaysHowManyInputsItLeftOut() =>
        Assert.Contains("\n(480 rows not shown)\n", Wide().ToString(), StringComparison.Ordinal);

    [Fact]
    public void SignsDoNotCancelAndEqualInputsKeepTheirOrder()
    {
        // Each value is the input itself, because the slopes are 1 and the reference is zero.
        var model = new TestRegressor(3, x => x[0] + x[1] + x[2]);
        var rows = Tensor.Create<double>([1, -3, -1, -1, 3, 1], [2, 3]);
        var result = Shap.Exact(model, Tensor.Create<double>([0, 0, 0], [1, 3]), rows, cancellationToken: Token);

        Assert.Equal(
            """
            Mean absolute SHAP values

            Input  Mean absolute SHAP value
            -----  ------------------------
            1                             3
            0                             1
            2                             1

            Method: exact, from every subset of the inputs.
            2 rows explained, against 1 reference row.
            The values are on the scale of the prediction.
            Base value: 0. It is the mean prediction for the reference rows, on the same scale.
            Inputs are numbered from 0, in the order of the columns.

            """.ReplaceLineEndings("\n"),
            result.ToString());
    }

    [Fact]
    public void ANoteGivesTheBaseValueAtTheDigitsOfTheTable()
    {
        var model = new TestRegressor(1, x => x[0]);
        var reference = Tensor.Create<double>([1, 1, 2], [3, 1]);
        var result = Shap.Exact(model, reference, Tensor.Create<double>([(4 / 3d) + 1], [1, 1]), cancellationToken: Token);

        // The value of the only input is exactly 1, so only the base value of 4/3 loses digits.
        var table = Table(result, ContentOptions.Default);
        Assert.Contains("Base value: 1.33333. ", string.Join('\n', Notes(table)), StringComparison.Ordinal);
        Assert.Equal(6, table.RoundedDigits);

        var all = Table(result, s_allDigits);
        Assert.Contains($"Base value: {result.BaseValue.ToString("R", CultureInfo.InvariantCulture)}. ", string.Join('\n', Notes(all)), StringComparison.Ordinal);
        Assert.Null(all.RoundedDigits);

        var german = Table(result, new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") });
        Assert.Contains("Base value: 1,33333. ", string.Join('\n', Notes(german)), StringComparison.Ordinal);
    }

    [Fact]
    public void SampledValuesSayHowTheyWereSampled()
    {
        var model = new TestRegressor(3, x => x[0] * x[1] * x[2]);
        var zeros = Tensor.Create<double>([0, 0, 0], [1, 3]);
        var ones = Tensor.Create<double>([1, 1, 1], [1, 3]);
        var result = Shap.Permutation(model, zeros, ones, pairs: 3, seed: 4, groups: [[2, 0], [1]], cancellationToken: Token);

        var notes = Notes(Table(result, ContentOptions.Default));

        Assert.Contains("Method: permutation, from 3 pairs of sampled orders for each row, with seed 4.", notes);
        Assert.Contains("The values have random error from the sampling, which tends to make a mean absolute value too large.", notes);
        Assert.Contains("Inputs are groups of columns, numbered from 0 in the order of the groups.", notes);
    }

    [Fact]
    public void AClassifierNamesItsScaleAndLabel()
    {
        var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
        var model = Classifiers.Logistic(1, new LabelRule(positiveLabel: 7, negativeLabel: 2)).Fit(x, [2, 7, 2, 7], cancellationToken: Token);

        var probability = Shap.ExactBinary(model, x, x, ShapOutput.Probability, cancellationToken: Token);
        var logOdds = Shap.LinearBinary(model, x, x, ShapOutput.LogOdds, cancellationToken: Token);

        Assert.Contains("The values are on the scale of the probability of label 7.", Notes(Table(probability, ContentOptions.Default)));
        Assert.Contains("The values are on the scale of the log odds of label 7.", Notes(Table(logOdds, ContentOptions.Default)));
        Assert.Contains("Method: linear, which gives exact values from the fitted slopes.", Notes(Table(logOdds, ContentOptions.Default)));
    }

    // Forty rows and 500 inputs. The slopes and values differ, so each input has its own mean.
    private static ShapResult Wide()
    {
        var cells = new double[40 * Inputs];
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = i * 7919L % 10007 / 10007d;
        }

        var x = Tensor.Create(cells, [40, Inputs]);
        double[] y = [.. Enumerable.Range(0, 40).Select(row => Math.Sqrt(row * 13 % 40))];
        return Shap.Linear(Regressors.Ridge(penalty: 1).Fit(x, y, cancellationToken: Token), x, x, cancellationToken: Token);
    }

    private static TableBlock Table(ShapResult result, ContentOptions options) =>
        Assert.IsType<TableBlock>(Assert.Single(result.ToContent(options).Blocks));

    private static (int Input, double Mean)[] Shown(TableBlock table) => [.. table.Rows.Select(row => (
        int.Parse(Text(row[0]), CultureInfo.InvariantCulture), double.Parse(Text(row[1]), CultureInfo.InvariantCulture)))];

    private static string[] Notes(TableBlock table) => [.. table.Notes.Select(Text)];

    private static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));
}
