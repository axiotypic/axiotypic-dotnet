// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GeneralizedLinearMixedModel;

namespace Axiotypic.Statistics.Regression;

/// <summary>Kenward-Roger tests of fits with a group variance of zero, or with perfectly correlated group effects.</summary>
public sealed class SingularMixedModelTests
{
    private const int Rows = 96;

    // The rows of ReferenceValues/mixed_models.R, which numbers rows and schools from 1.
    private static readonly double[] s_x = [.. Enumerable.Range(0, Rows).Select(i => new double[] { -2, -1, 0, 0, 1, 2 }[i % 6])];
    private static readonly double[] s_z = [.. Enumerable.Range(1, Rows).Select(i => Math.Sin(i * 0.83))];
    private static readonly double[] s_shift = [.. Enumerable.Range(1, Rows).Select(i => 0.15 * Math.Cos(i * 1.1))];
    private static readonly double[] s_school = [.. Enumerable.Range(0, Rows).Select(i => 0.5 * Math.Sin((i / 6 + 1) * 1.7))];
    private static readonly double[] s_flat = [.. Enumerable.Range(1, Rows).Select(i =>
        3 + 0.4 * s_x[i - 1] + 0.4 * Math.Sin(i * 2.3) + 0.2 * Math.Cos(i * 0.7) + s_shift[i - 1])];

    [Theory]
    [InlineData("kenwardRogerNoVariance", MixedModelFactorization.Dense)]
    [InlineData("kenwardRogerNoVariance", MixedModelFactorization.Sparse)]
    [InlineData("kenwardRogerCorrelationOne", MixedModelFactorization.Dense)]
    [InlineData("kenwardRogerCorrelationOne", MixedModelFactorization.Sparse)]
    [InlineData("kenwardRogerNoSlopeVariance", MixedModelFactorization.Dense)]
    [InlineData("kenwardRogerNoSlopeVariance", MixedModelFactorization.Sparse)]
    public void KenwardRogerMatchesR(string name, MixedModelFactorization factorization)
    {
        const double tolerance = 2e-6;
        var line = new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Build();
        var (slope, local, structure) = name switch
        {
            "kenwardRogerNoVariance" => (0, new DesignMatrixBuilder(Rows).Intercept().Build(), Covariance.Unstructured),
            "kenwardRogerCorrelationOne" => (0.6, line, Covariance.Unstructured),
            _ => (0.0, line, Covariance.Diagonal),
        };
        var level = name == "kenwardRogerNoVariance" ? 0 : 1;
        var y = s_flat.Select((value, i) => value + level * s_school[i] * (1 + slope * s_x[i])).ToArray();
        var keep = Enumerable.Range(0, Rows).Where(i => (i + 1) % 7 != 0 && (s_x[i] != 2 || (i / 6 + 1) % 3 != 0)).ToArray();
        var spec = new RegressionSpec(line, Response.Gaussian(y), Link.Identity, Offset.Fixed(s_shift))
            .WithVarying(Groups([.. Enumerable.Range(0, Rows).Select(i => i / 6)], "school"), local, structure);
        var fit = Fit(spec.SelectRows(keep), factorization: factorization).GetFitOrThrow();
        Assert.True(fit.IsSingular);

        var reference = ModelReference.Mixed(name);
        var kr = fit.KenwardRoger;
        reference.CheckMatrix("covariance", kr.Covariance, 2e-8);
        var single = kr.TTest(Contrast.Linear(fit.Schema, [1, 0.7]).EqualTo([3]));
        Assert.True(single.IsFitSingular);
        reference.Check("single.estimate", single.Estimate, tolerance);
        reference.Check("single.standardError", single.StandardError, tolerance);
        reference.Check("single.degreesOfFreedom", single.DegreesOfFreedom, tolerance);
        reference.Check("single.statistic", single.Statistic, tolerance);
        reference.Check("single.pValue", single.PValue, tolerance);

        var both = Contrast.Stack([.. fit.Schema.Columns.Select(Contrast.ForColumn)]);
        var joint = kr.WaldTest(both.EqualTo([3, 0.3]));
        Assert.True(joint.IsFitSingular);
        reference.Check("joint.degreesOfFreedom", joint.DenominatorDegreesOfFreedom, tolerance);
        reference.Check("joint.scaling", joint.Scaling, tolerance);
        reference.Check("joint.statistic", joint.Statistic, tolerance);
        reference.Check("joint.pValue", joint.PValue, tolerance);
    }

    [Fact]
    public void KenwardRogerMatchesRForCrossedGroups()
    {
        // The schools have a correlation of one, and the readers no variance.
        const double tolerance = 5e-6;
        var readers = Enumerable.Range(1, Rows).Select(i => (3 * ((i - 1) / 6 + 1) + i + i / 4) % 5).ToArray();
        var y = s_flat.Select((value, i) => value + s_school[i] * (1 + 0.6 * s_x[i]) + 0.6 * s_z[i]).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Continuous("z", s_z).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity, Offset.Fixed(s_shift))
            .WithVarying(Groups([.. Enumerable.Range(0, Rows).Select(i => i / 6)], "school"),
                new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Build())
            .WithVarying(Groups(readers, "reader"), new DesignMatrixBuilder(Rows).Intercept().Build());
        var fit = Fit(spec).GetFitOrThrow();
        Assert.All(fit.Varying, effects => Assert.True(effects.IsSingular));

        var reference = ModelReference.Mixed("kenwardRogerCrossedLimit");
        var kr = fit.KenwardRoger;
        reference.CheckMatrix("covariance", kr.Covariance, 5e-8);
        // The readers do not differ in this fit, so their deviations have no error.
        var schools = fit.Varying[0].ModeErrors;
        reference.CheckVector("firstGroupErrors", [schools[0, 0], schools[0, 1], fit.Varying[1].ModeErrors[0, 0]], 5e-6);
        Check("partial", Contrast.Stack(Contrast.Linear(fit.Schema, [1, 0.5, 0]), Contrast.Linear(fit.Schema, [0, -1, 1])).EqualTo([3.15, 0.3]));
        Check("full", Contrast.Stack([.. fit.Schema.Columns.Select(Contrast.ForColumn)]).EqualTo([3, 0.3, 0.6]));

        void Check(string path, LinearHypothesis hypothesis)
        {
            var test = kr.WaldTest(hypothesis);
            reference.Check($"{path}.degreesOfFreedom", test.DenominatorDegreesOfFreedom, tolerance);
            reference.Check($"{path}.scaling", test.Scaling, tolerance);
            reference.Check($"{path}.statistic", test.Statistic, tolerance);
            reference.Check($"{path}.pValue", test.PValue, tolerance);
        }
    }

    [Theory]
    [InlineData(1, Covariance.Diagonal)]
    [InlineData(1, Covariance.Unstructured)]
    [InlineData(1e6, Covariance.Diagonal)]
    [InlineData(1e6, Covariance.Unstructured)]
    public void ALargeVarianceDoesNotChangeTheTestOfAnother(double scale, Covariance structure)
    {
        // Six groups of four rows have the same slope and errors, so the slope variance is zero. The squared standard error of
        // the slope is then the residual variance over the sum of 24 squares. The design is balanced, so each test has one degree
        // of freedom less than there are groups, whatever the variances are.
        double[] levels = [-3, 5, 1, -4, 2, -1];
        var keys = Enumerable.Range(0, 24).Select(i => i / 4).ToArray();
        var x = keys.Select((_, i) => i % 2 == 0 ? -1.0 : 1).ToArray();
        var line = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var y = keys.Select((g, i) => scale * levels[g] + 0.5 * x[i] + (i % 4 < 2 ? 1 : -1)).ToArray();
        var fit = Fit(new RegressionSpec(line, Response.Gaussian(y), Link.Identity).WithVarying(Groups(keys, "g"), line, structure)).GetFitOrThrow();
        Assert.True(fit.IsSingular);

        var test = fit.KenwardRoger.GetCoefficientTest(1);
        Assert.Equal(0.5, test.Estimate, 1e-9);
        Assert.Equal(Math.Sqrt(fit.Dispersion / 24), test.StandardError, 1e-12);
        Assert.Equal(5, test.DegreesOfFreedom, 1e-8);
        Assert.Equal(5, fit.KenwardRoger.GetCoefficientTest(0).DegreesOfFreedom, 1e-8);
    }

    [Fact]
    public void TheTestDoesNotJumpWhereAVarianceReachesZero()
    {
        // Unequal groups in two arms, with errors that add up to zero in each group. Search for the size of the group effects at
        // which the fit stops being singular.
        int[] sizes = [3, 8, 4, 6, 3, 5];
        double[] effects = [0.4, -0.9, -0.5, 1, 0.1, -0.1];
        var keys = sizes.SelectMany((size, g) => Enumerable.Repeat(g, size)).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("arm", [.. keys.Select(g => g % 2.0)]).Build();
        var local = new DesignMatrixBuilder(keys.Length).Intercept().Build();
        var (low, high) = (0.0, 4.0);
        var errors = keys.Select((g, i) => (Group: g, Value: Math.Sin(12.9898 * i))).ToArray();
        var means = errors.GroupBy(row => row.Group).Select(group => group.Average(row => row.Value)).ToArray();
        Assert.True(FitWith(low).IsSingular);
        Assert.False(FitWith(high).IsSingular);
        while (high - low > 1e-9)
        {
            var middle = (low + high) / 2;
            (low, high) = FitWith(middle).IsSingular ? (middle, high) : (low, middle);
        }

        var (before, after) = (FitWith(low).KenwardRoger.GetCoefficientTest(1), FitWith(high).KenwardRoger.GetCoefficientTest(1));
        Assert.Equal((true, false), (before.IsFitSingular, after.IsFitSingular));

        // The search leaves zero when the variance would be about 1e-4 of the residual variance, which allows a small step. A test
        // that ignored the groups would have 27 degrees of freedom, and not about five.
        Assert.Equal(4.95, before.DegreesOfFreedom, 0.005);
        Assert.Equal(before.DegreesOfFreedom, after.DegreesOfFreedom, 0.002);
        Assert.Equal(before.StandardError, after.StandardError, 1e-4);
        Assert.Equal(before.PValue, after.PValue, 1e-3);

        MixedModelFit FitWith(double size) => Fit(new RegressionSpec(design,
            Response.Gaussian([.. errors.Select(row => size * effects[row.Group] + row.Value - means[row.Group])]), Link.Identity)
            .WithVarying(Groups(keys, "g"), local)).GetFitOrThrow();
    }

    [Theory]
    [InlineData(1e-8, 0)]
    [InlineData(1e8, 0)]
    [InlineData(1, 2000)]
    public void TheTestDoesNotDependOnTheUnitsOrOriginOfAPredictor(double unit, double origin)
    {
        var y = s_flat.Select((value, i) => value + s_school[i] * (1 + 0.6 * s_x[i])).ToArray();
        var expected = FitWith(s_x).KenwardRoger.GetCoefficientTest(1);
        var test = FitWith([.. s_x.Select(x => unit * x + origin)]).KenwardRoger.GetCoefficientTest(1);
        Assert.Equal(expected.DegreesOfFreedom, test.DegreesOfFreedom, 1e-5);
        Assert.Equal(expected.StandardError, unit * test.StandardError, 1e-7);

        MixedModelFit FitWith(double[] x)
        {
            var line = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
            var fit = Fit(new RegressionSpec(line, Response.Gaussian(y), Link.Identity)
                .WithVarying(Groups([.. Enumerable.Range(0, Rows).Select(i => i / 6)], "school"), line)).GetFitOrThrow();
            Assert.True(fit.IsSingular);
            return fit;
        }
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    public void SatterthwaiteSuggestsKenwardRoger(MixedModelMethod method)
    {
        var design = new DesignMatrixBuilder(Rows).Intercept().Build();
        var fit = Fit(new RegressionSpec(design, Response.Gaussian(s_flat), Link.Identity)
            .WithVarying(Groups([.. Enumerable.Range(0, Rows).Select(i => i / 6)], "school"), design), method).GetFitOrThrow();
        Assert.True(fit.IsSingular);
        var error = Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(0));
        Assert.Contains("Use KenwardRoger, which needs a REML fit.", error.Message, StringComparison.Ordinal);
        Assert.Contains("Do not remove a group term", error.Message, StringComparison.Ordinal);
    }

    private static GroupIndex<int> Groups(int[] keys, string name) => GroupIndex.Create(Series.Create(keys, name: name), [.. keys.Distinct()]);
}
