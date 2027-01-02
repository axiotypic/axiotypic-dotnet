// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class ShapContentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void MagnitudesUseEveryQueryAndKeepInputOrderForTies()
    {
        const double Tolerance = 1e-12;
        var model = new TestRegressor(4, x => 1.5 + x.Sum());
        var reference = Tensor.Create<double>([0, 0, 0, 0], [1, 4]);
        var rows = Tensor.Create<double>([1, 2, 3, 4, -6, -1, -3, -4, 0, 0, 1, 0], [3, 4]);
        var result = Shap.Exact(model, reference, rows, [[0], [2], [1, 3]], cancellationToken: Token);
        var options = new ContentOptions { MaxDigits = null };
        var table = Table(result, options);
        Assert.Equal(["Input", "Mean absolute SHAP"], table.Columns.Select(c => c.Text.ToString()));
        Assert.Equal(["2", "0", "1"], table.Rows.Select(row => row[0].ToString()));
        foreach (var cells in table.Rows)
        {
            var input = int.Parse(cells[0].ToString(), CultureInfo.InvariantCulture);
            var expected = Enumerable.Range(0, result.Predictions.Length).Average(row => Math.Abs(result.Values[row, input]));
            var printed = double.Parse(cells[1].ToString(), CultureInfo.InvariantCulture);
            Assert.Equal(expected, printed, Tolerance);
            Assert.Equal(result.GetMeanAbsoluteContribution(input), printed);
        }

        var text = result.ToString();
        Assert.Equal(TextContentWriter.Render(result), text);
        Assert.Contains("Exact SHAP on the Prediction scale for 3 query rows and 1 reference row.", text, StringComparison.Ordinal);
        Assert.Contains("The base value is 1.5.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("positive label", text, StringComparison.Ordinal);
        var limited = Table(result, new ContentOptions { MaxRows = 1, MaxDigits = 3 });
        Assert.Equal("3.67", limited.Rows[0][1].ToString());
        Assert.Equal(3, limited.RoundedDigits);
        Assert.Equal(new OmittedRows(1, 2), limited.OmittedRows);
    }

    [Fact]
    public void OppositeContributionsOfTwoHaveAMeanOfZeroAndAMeanMagnitudeOfTwo()
    {
        // Every number here is a small integer, so the arithmetic is exact and the first two inputs tie.
        var model = new TestRegressor(3, x => 1 + x[0] + x[1] + 3 * x[2]);
        var reference = Tensor.Create<double>([0, 0, 0], [1, 3]);
        var rows = Tensor.Create<double>([-2, 2, 1, 2, -2, 1], [2, 3]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal([-2, 2, 3], result.GetValues(0).ToArray());
        Assert.Equal([2, -2, 3], result.GetValues(1).ToArray());
        Assert.Equal(2, result.GetMeanAbsoluteContribution(0));
        Assert.Equal(2, result.GetMeanAbsoluteContribution(1));
        Assert.Equal(3, result.GetMeanAbsoluteContribution(2));
        Assert.Equal(["2", "0", "1"], Table(result, ContentOptions.Default).Rows.Select(row => row[0].ToString()));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => result.GetMeanAbsoluteContribution(-1));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => result.GetMeanAbsoluteContribution(3));
    }

    [Theory]
    [InlineData(ShapOutput.Probability)]
    [InlineData(ShapOutput.LogOdds)]
    public void AClassifierReportNamesItsScaleAndPositiveLabel(ShapOutput output)
    {
        var x = Tensor.Create<double>([1, 2, 4, 5], [4, 1]);
        var model = Classifiers.Logistic(1, new LabelRule(2, 7)).Fit(x, [2, 7, 2, 7], cancellationToken: Token);
        var rows = Tensor.Create<double>([1, 5], [2, 1]);
        var text = Shap.ExactBinary(model, x, rows, output, cancellationToken: Token).ToString();
        Assert.Contains($"Exact SHAP on the {output} scale for 2 query rows and 4 reference rows.", text, StringComparison.Ordinal);
        Assert.Contains("The positive label is 2.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFormatterForTheOutputNamesTheScale()
    {
        var model = new TestRegressor(1, x => x[0]);
        var result = Shap.Exact(model, Tensor.Create<double>([0], [1, 1]), Tensor.Create<double>([1], [1, 1]), cancellationToken: Token);
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<ShapOutput>((_, _) => RichContent.Create(new ParagraphBlock("kilogram"))),
        };
        Assert.Contains("Exact SHAP on the kilogram scale for", TextContentWriter.Render(result, options), StringComparison.Ordinal);
    }

    [Fact]
    public void ALongRankingShowsTheLargestInputsAndCountsOnlyThoseOmitted()
    {
        const int Width = 500;
        var model = new TestRegressor(Width, x => x.Sum());
        var reference = Tensor.Create<double>(new double[Width], [1, Width]);
        var rows = Tensor.Create(Enumerable.Range(0, Width).Select(i => (double)i).ToArray(), [1, Width]);
        var result = Shap.Permutation(model, reference, rows, 1, 42, cancellationToken: Token);
        var options = new ContentOptions { MaxRows = 3 };
        var table = Table(result, options);
        Assert.Equal(["499", "498", "497"], table.Rows.Select(row => row[0].ToString()));
        Assert.Equal(new OmittedRows(3, 497), table.OmittedRows);
        var text = TextContentWriter.Render(result, options);
        Assert.Contains("497 rows not shown", text, StringComparison.Ordinal);
        Assert.Contains("Permutation SHAP on the Prediction scale for 1 query row and 1 reference row.", text, StringComparison.Ordinal);
        var all = Table(result, options with { MaxRows = null });
        Assert.Equal(Width, all.Rows.Length);
        Assert.Null(all.OmittedRows);
    }

    [Fact]
    public void TheMeanMagnitudeStaysFiniteWhenTheSumOverflows()
    {
        var model = new TestRegressor(2, x => x[0] + x[1]);
        var reference = Tensor.Create<double>([0, 0], [1, 2]);
        var rows = Tensor.Create<double>([double.MaxValue, 0, -double.MaxValue, 0], [2, 2]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        var table = Table(result, new ContentOptions { MaxDigits = null });
        Assert.Equal(double.MaxValue.ToString(CultureInfo.InvariantCulture), table.Rows[0][1].ToString());
    }

    [Fact]
    public void TheBaseValueHasTheSameLimitOnDigitsAsTheTable()
    {
        // The mean prediction for the reference rows is 1/3. The only contribution is 2/3, less rounding.
        var model = new TestRegressor(1, x => x[0]);
        var result = Shap.Exact(model, Tensor.Create<double>([0, 0, 1], [3, 1]), Tensor.Create<double>([1], [1, 1]), cancellationToken: Token);

        Assert.Contains("The base value is 0.333333.", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("The base value is 0,333.", TextContentWriter.Render(result,
            new ContentOptions { MaxDigits = 3, FormatProvider = CultureInfo.GetCultureInfo("de-DE") }), StringComparison.Ordinal);
        Assert.Contains($"The base value is {result.BaseValue.ToString(CultureInfo.InvariantCulture)}.",
            TextContentWriter.Render(result, new ContentOptions { MaxDigits = null }), StringComparison.Ordinal);

        // Only the base value loses digits here, and the table still says that numbers are rounded.
        var whole = Shap.Exact(model, Tensor.Create<double>([1d / 3], [1, 1]), Tensor.Create<double>([1d / 3], [1, 1]), cancellationToken: Token);
        Assert.Equal("0", Table(whole, ContentOptions.Default).Rows[0][1].ToString());
        Assert.Equal(6, Table(whole, ContentOptions.Default).RoundedDigits);
    }

    [Fact]
    public void OnlySampledValuesHaveANoteAboutSamplingError()
    {
        const string Note = "Sampling error tends to make a mean absolute value too large.";
        var model = new TestRegressor(2, x => x[0] * x[1]);
        var reference = Tensor.Create<double>([0, 0], [1, 2]);
        var rows = Tensor.Create<double>([1, 2], [1, 2]);

        Assert.Contains(Note, Shap.Permutation(model, reference, rows, 2, 42, cancellationToken: Token).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Note, Shap.Exact(model, reference, rows, cancellationToken: Token).ToString(), StringComparison.Ordinal);
    }

    private static TableBlock Table(ShapResult result, ContentOptions options) =>
        Assert.IsType<TableBlock>(Assert.Single(result.ToContent(options).Blocks));
}
