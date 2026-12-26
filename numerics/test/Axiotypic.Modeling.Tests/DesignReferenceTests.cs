// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling.Reference;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Modeling;

public sealed class DesignReferenceTests
{
    [Fact]
    public void CenteredAgeAndTreatmentCodingMatchTheWorkedDesign()
    {
        var center = GroupExample.Ages.ToArray().Average();
        Assert.Equal(10, center);
        for (var row = 0; row < GroupExample.Ages.Length; row++)
        {
            var age = GroupExample.Ages[row] - center;
            var b = GroupExample.Groups[row] == 'B' ? 1 : 0;
            var c = GroupExample.Groups[row] == 'C' ? 1 : 0;
            double[] encoded = [1, age, b, c, age * b, age * c];
            Assert.Equal(GroupExample.Row(row).ToArray(), encoded);
            Assert.InRange(GroupExample.Successes[row], 0, GroupExample.Trials[row]);
        }

        // A term can produce more than one coefficient. Test both interaction columns jointly.
        Assert.Equal([4, 5], Enumerable.Range(0, 6).Where(i => GroupExample.Terms[i] == 3).ToArray());
    }

    [Fact]
    public void AtTwelveTheInteractionChangesTheContrast()
    {
        var a = GroupExample.Row(2);
        var b = GroupExample.Row(5);
        var difference = new double[a.Length];
        for (var i = 0; i < a.Length; i++)
        {
            difference[i] = b[i] - a[i];
        }

        Assert.Equal(GroupExample.Contrast.ToArray(), difference);
        Assert.Equal(5, Dot(difference, difference));
        var beta = GroupExample.Beta;
        Assert.Equal(2, Dot(difference, beta));
        Assert.Equal(1, Dot(GroupExample.Row(4), beta) - Dot(GroupExample.Row(1), beta));
        Assert.Equal(0.5, Dot(a, beta));
        Assert.Equal(2.5, Dot(b, beta));
        Assert.Equal(0.301682488776902, Probability(Dot(b, beta)) - Probability(Dot(a, beta)), 12);

        static double Probability(double logOdds) => 1 / (1 + Math.Exp(-logOdds));
    }

    [Fact]
    public void ExistingScalarRegressionAgreesWithTheGaussianExample()
    {
        var x = GaussianExample.X;
        var y = GaussianExample.Y;
        var fit = LinearRegression.Fit(x, y);
        Assert.Equal(GaussianExample.LeastSquares[0], fit.Intercept, 12);
        Assert.Equal(GaussianExample.LeastSquares[1], fit.Slope, 12);
        Assert.Equal(1, fit.DegreesOfFreedom);
        Assert.Equal(0.5, fit.InterceptStandardError * fit.InterceptStandardError, 12);
        Assert.Equal(0.75, fit.SlopeStandardError * fit.SlopeStandardError, 12);
        var rss = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            var row = GaussianExample.Design.Slice(2 * i, 2);
            Assert.Equal(1, row[0]);
            Assert.Equal(x[i], row[1]);
            var residual = y[i] - Dot(row, GaussianExample.LeastSquares);
            rss += residual * residual;
        }

        Assert.Equal(1.5, rss);
        Assert.Equal(5, Dot(GaussianExample.Prediction, [1, 2]));
        Assert.Equal(6, fit.Predict(GaussianExample.Prediction[1]), 12);
    }

    private static double Dot(ReadOnlySpan<double> row, ReadOnlySpan<double> values)
    {
        Assert.Equal(row.Length, values.Length);
        var sum = 0.0;
        for (var i = 0; i < row.Length; i++)
        {
            sum += row[i] * values[i];
        }

        return sum;
    }
}
