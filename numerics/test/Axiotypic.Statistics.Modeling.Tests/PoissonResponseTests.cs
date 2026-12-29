// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Modeling;

public sealed class PoissonResponseTests
{
    [Fact]
    public void BuilderSeriesAndReusableRecipesAgreeAndOwnTheirInputs()
    {
        var events = Series.Create([0, 2, 7], name: "events");
        var time = Series.Create([1d, 2, 3], name: "hours");
        var x = Series.Create([-1d, 0, 1], name: "x");
        DataFrame frame = [events, time, x];
        var recipe = Formula.Poisson("events").On(Formula.Intercept + Formula.Continuous<double>("x"),
            offset: Formula.LogExposure("hours"));
        var built = new RegressionSpec(new DesignMatrixBuilder().Intercept().Continuous(x).Build(),
            Response.Poisson(events), Link.Log, Offset.LogExposure(time));
        var direct = Poisson(events).On(Intercept + x, offset: Offset.LogExposure(time));
        var bound = recipe.Bind(frame);
        events[2] = 8;
        time[1] = 10;
        foreach (var spec in new[] { built, direct, bound })
        {
            var y = Assert.IsType<PoissonResponse>(spec.Response);
            Assert.Equal(Family.Poisson, y.Family);
            Assert.Equal(Link.Log, spec.Link);
            Assert.Equal([0, 2, 7], y.Counts.ToArray());
            Assert.Equal(Math.Log(2), spec.Offset!.Values[1]);
            var beta = spec.Design.Schema.BindCoefficients([Math.Log(2), Math.Log(3)]);
            var expected = new[] { 2.0 / 3, 4, 18 };
            var means = spec.PredictMean(beta);
            var exposure = Offset.LogExposure([2d, 4, 6]);
            var doubled = spec.PredictMean(spec.Design, beta, exposure);
            var eta = spec.LinearPredictor(spec.Design, beta, exposure);
            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(expected[i], means[i], 12);
                Assert.Equal(Math.Log(2 * expected[i]), eta[i], 12);
                Assert.Equal(doubled[i], spec.InverseLink(eta[i]));
                Assert.Equal(2 * expected[i], doubled[i], 12);
            }

            var reduced = spec.Without(spec.Design.Schema.Term("x"));
            Assert.Same(y, reduced.Response);
            Assert.Same(spec.Offset, reduced.Offset);
            Assert.Throws<ArgumentException>(() => spec.PredictMean(spec.Design, beta));
            Assert.Throws<ArgumentException>(() => spec.PredictMean(spec.Design, beta, Offset.Fixed([0d, 0, 0])));
            Assert.Throws<ArgumentException>(() => spec.PredictMean(spec.Design, beta, Offset.LogExposure([2d])));
        }

        Assert.Equal(8, ((PoissonResponse)recipe.Bind(frame).Response).Counts[2]);
        Assert.Equal(Math.Log(10), recipe.Bind(frame).Offset!.Values[1]);
    }

    [Fact]
    public void TypedCountsPreserveMissingRowsAndLogConstants()
    {
        var events = Series.Create<NaInt<long>>([0, NaInt<long>.Na, 32, int.MaxValue], name: "events");
        DataFrame frame = [events];
        var spec = Formula.Poisson<NaInt<long>>("events").On(Formula.Intercept).Bind(frame);
        Assert.Equal(new MissingObservation("events", 1), Assert.Single(spec.Missing));
        var y = Assert.IsType<PoissonResponse>(spec.Response);
        Assert.Equal([false, true, false, false], y.Missing.ToArray());
        Assert.Equal(0, y.LogFactorial(0));
        Assert.True(double.IsNaN(y.LogFactorial(1)));
        Assert.Equal(81.55795945611503, y.LogFactorial(2), 12);
        Assert.Equal(-11.66271983168980, y.SaturatedLogLikelihood(3), 12);
    }

    // Reference values with 50 digits, from a sum of logarithms.
    [Theory]
    [InlineData(3, 1.7917594692280550, -1.4959226032237259)]
    [InlineData(12, 19.987214495661886, -2.1683346982058824)]
    [InlineData(31, 78.092223553315311, -2.6386202142757770)]
    public void SmallCountsKeepTheirDigits(int count, double logFactorial, double saturated)
    {
        var y = Response.Poisson([count]);
        Assert.Equal(logFactorial, y.LogFactorial(0), 1e-15 * logFactorial);
        Assert.Equal(saturated, y.SaturatedLogLikelihood(0), -1e-15 * saturated);
    }

    [Fact]
    public void CountsExposuresAndRolesAreChecked()
    {
        Assert.Throws<ArgumentException>(() => Response.Poisson([-1]));
        Assert.Throws<ArgumentException>(() => Response.Poisson<double>([0.1]));
        Assert.Throws<ArgumentException>(() => Response.Poisson<long>([2147483648L]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Response.Poisson(Array.Empty<int>()));
        Assert.Throws<ArgumentException>(() => Formula.Poisson("y").On(Formula.Intercept, Link.Logit));
        Assert.Throws<ArgumentException>(() => Formula.Poisson("y").On(Formula.Intercept, offset: Formula.LogExposure("y")));
        foreach (var bad in new[] { 0d, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsAny<ArgumentException>(() => Offset.LogExposure([bad]));
        }

        var design = new DesignMatrixBuilder(1).Intercept().Build();
        Assert.Throws<ArgumentException>(() => new RegressionSpec(design, Response.Gaussian([1]), Link.Identity, Offset.LogExposure([1d])));
        Assert.Throws<ArgumentException>(() => new RegressionSpec(design, Response.Poisson([1]), Link.Identity));
        var spec = new RegressionSpec(design, Response.Poisson([1]), Link.Log);
        var beta = design.Schema.BindCoefficients([1000]);
        Assert.Equal(1000, spec.LinearPredictor(beta)[0]);
        Assert.Equal(double.PositiveInfinity, spec.InverseLink(1000));
        Assert.Throws<OverflowException>(() => spec.PredictMean(beta));
        Assert.Equal(0, spec.PredictMean(design.Schema.BindCoefficients([-1000]))[0]);
    }
}
