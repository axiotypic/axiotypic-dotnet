// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.Learning.Explainability;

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
        }

        var text = result.ToString();
        Assert.Equal(TextContentWriter.Render(result), text);
        Assert.Contains("Exact", text, StringComparison.Ordinal);
        Assert.Contains("3 rows", text, StringComparison.Ordinal);
        Assert.Contains("1.5", text, StringComparison.Ordinal);
        var limited = Table(result, new ContentOptions { MaxRows = 1, MaxDigits = 3 });
        Assert.Equal("3.67", limited.Rows[0][1].ToString());
        Assert.Equal(3, limited.RoundedDigits);
        Assert.Equal(new OmittedRows(1, 2), limited.Omitted);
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
        Assert.Equal(new OmittedRows(3, 497), table.Omitted);
        var text = TextContentWriter.Render(result, options);
        Assert.Contains("497 rows not shown", text, StringComparison.Ordinal);
        Assert.Contains("Permutation", text, StringComparison.Ordinal);
        Assert.Contains("1 row.", text, StringComparison.Ordinal);
        var all = Table(result, options with { MaxRows = null });
        Assert.Equal(Width, all.Rows.Length);
        Assert.Null(all.Omitted);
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

    private static TableBlock Table(ShapResult result, ContentOptions options) =>
        Assert.IsType<TableBlock>(Assert.Single(result.ToContent(options).Blocks));
}
