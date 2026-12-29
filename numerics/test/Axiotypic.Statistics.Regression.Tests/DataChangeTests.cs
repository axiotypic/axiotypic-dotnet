// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Changes to the data whose effect on a fit is known, checked for every regression model.</summary>
/// <remarks>
/// The models come from the values of <see cref="Family"/>, so a new family fails until <see cref="Rows"/> has data for it.
/// Each check compares two fits of this library. A model can pass them all and still be wrong, for example if its variances
/// are all too large by the same factor.
/// </remarks>
public sealed class DataChangeTests
{
    // The search of a model with groups stops at a gradient of 1e-8. Allow a hundred times that, in standard errors.
    private const double Tolerance = 1e-6;

    // The coefficients are those of the intercept, x and z.
    private const int Coefficients = 3;

    private static readonly Dictionary<string, Change> s_changes = new()
    {
        ["another row order"] = new((_, rows) => [.. rows.Select((_, i) => rows[i * 11 % rows.Length])]),
        ["x times 1,000"] = new((_, rows) => [.. rows.Select(row => row with { X = 1000 * row.X })]) { Units = 1000 },
        // A search that ignores the units of x can still end in the right place with a factor of 1,000, but not with this one.
        ["x divided by 1,000,000"] = new((_, rows) => [.. rows.Select(row => row with { X = 1e-6 * row.X })]) { Units = 1e-6 },
        ["0.3 x in the offset"] = new((_, rows) => [.. rows.Select(row => row with { Offset = row.Offset + (0.3 * row.X) })])
        {
            Shift = 0.3,
        },
        // The second copy has groups of its own. REML allows for the number of coefficients, so its variances do not halve
        // exactly.
        ["two copies"] = new((_, rows) => [.. rows, .. rows.Select(row => row with { Group = row.Group + 100 })])
        {
            Halves = true,
            Applies = (_, method) => method != MixedModelMethod.RestrictedMaximumLikelihood,
        },
        ["counts in parts"] = new((family, rows) => [.. rows.SelectMany(row => Parts(family, row))])
        {
            Applies = (family, _) => family != Family.Gaussian,
        },
    };

    public static TheoryData<Family, MixedModelMethod?, string> Cases
    {
        get
        {
            var cases = new TheoryData<Family, MixedModelMethod?, string>();
            foreach (var family in Enum.GetValues<Family>())
            {
                // The model without groups has no method.
                foreach (var method in (MixedModelMethod?[])[null, .. Methods(family)])
                {
                    foreach (var (name, change) in s_changes)
                    {
                        if (change.Applies(family, method))
                        {
                            cases.Add(family, method, name);
                        }
                    }
                }
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AChangeToTheDataHasItsKnownEffect(Family family, MixedModelMethod? method, string name)
    {
        var change = s_changes[name];
        var rows = Rows(family);
        var changed = change.Apply(family, rows);
        Assert.NotEqual(rows, changed);
        // A Gaussian fit without groups divides the sum of squares by the residual degrees of freedom. Two copies more than
        // double them.
        var factor = !change.Halves ? 1
            : family != Family.Gaussian || method is not null ? 0.5
            : (rows.Length - Coefficients) / (double)(changed.Length - Coefficients);

        var before = Fit(family, method, rows);
        var after = Fit(family, method, changed);
        double[] units = [1, change.Units, 1];
        double[] shift = [0, change.Shift, 0];
        var errors = units.Select((unit, i) => Math.Sqrt(factor * before.Covariance[i * (Coefficients + 1)]) / unit).ToArray();
        for (var i = 0; i < Coefficients; i++)
        {
            var expected = (before.Values[i] - shift[i]) / units[i];
            Assert.InRange(Math.Abs(after.Values[i] - expected) / errors[i], 0, Tolerance);
            for (var j = 0; j < Coefficients; j++)
            {
                var cell = (i * Coefficients) + j;
                var covariance = factor * before.Covariance[cell] / (units[i] * units[j]);
                Assert.InRange(Math.Abs(after.Covariance[cell] - covariance) / (errors[i] * errors[j]), 0, Tolerance);
            }
        }
    }

    // A new link or method fails here until the list has it.
    [Fact]
    public void TheListHasEveryLinkAndMethodThatAFamilyAccepts()
    {
        foreach (var family in Enum.GetValues<Family>())
        {
            var rows = Rows(family);
            Assert.Equal([LinkOf(family)], Enum.GetValues<Link>().Where(link => Accepts(() => Specify(family, link, rows))));
            // Automatic chooses one of the other methods.
            Assert.Equal(Methods(family), Enum.GetValues<MixedModelMethod>().Where(method =>
                method != MixedModelMethod.Automatic && Accepts(() => Fit(family, method, rows))));
        }

        static bool Accepts(Func<object> call)
        {
            try
            {
                _ = call();
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }

    private static MixedModelMethod[] Methods(Family family) => family == Family.Gaussian
        ? [MixedModelMethod.MaximumLikelihood, MixedModelMethod.RestrictedMaximumLikelihood]
        : [MixedModelMethod.Laplace, MixedModelMethod.AdaptiveQuadrature];

    private static Link LinkOf(Family family) => family switch
    {
        Family.Gaussian => Link.Identity,
        Family.Binomial => Link.Logit,
        Family.Poisson => Link.Log,
        _ => throw Unknown(family),
    };

    private static ArgumentOutOfRangeException Unknown(Family family) =>
        new(nameof(family), family, "Give this family a link, a response and data, so that every check runs.");

    // Ten groups of six rows. The groups differ in their level and in the slope of x.
    private static Row[] Rows(Family family) => [.. Enumerable.Range(0, 60).Select(i =>
    {
        var group = i / 6;
        var (x, z, offset) = (Math.Sin(1.7 * i) + (0.1 * (i % 5)), Math.Cos(2.9 * i), Math.Log(1 + (i % 4)));
        var predictor = offset - 0.4 + (0.7 * x) - (0.5 * z) + (0.9 * Math.Sin(2.3 * group)) + (0.6 * x * Math.Cos(3.1 * group))
            + (0.4 * Math.Sin(12.9898 * i));
        var trials = 4 + (i % 5);
        return family switch
        {
            Family.Gaussian => new Row(x, z, offset, group, predictor),
            Family.Binomial => new Row(x, z, offset, group, Math.Round(trials / (1 + Math.Exp(-predictor))), trials),
            Family.Poisson => new Row(x, z, offset, group, Math.Round(Math.Exp(predictor))),
            _ => throw Unknown(family),
        };
    })];

    // Single trials, or two parts of an exposure.
    private static Row[] Parts(Family family, Row row)
    {
        if (family == Family.Binomial)
        {
            return [.. Enumerable.Range(0, row.Trials).Select(i => row with { Response = i < row.Response ? 1 : 0, Trials = 1 })];
        }

        var first = Math.Floor(row.Response / 3);
        return
        [
            row with { Response = first, Offset = row.Offset + Math.Log(0.4) },
            row with { Response = row.Response - first, Offset = row.Offset + Math.Log(0.6) },
        ];
    }

    private static RegressionSpec Specify(Family family, Link link, Row[] rows)
    {
        double[] responses = [.. rows.Select(row => row.Response)];
        Response response = family switch
        {
            Family.Gaussian => Response.Gaussian(responses),
            Family.Binomial => Response.Binomial(Counts(), [.. rows.Select(row => row.Trials)]),
            Family.Poisson => Response.Poisson(Counts()),
            _ => throw Unknown(family),
        };
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [.. rows.Select(row => row.X)])
            .Continuous("z", [.. rows.Select(row => row.Z)]).Build();
        return new RegressionSpec(design, response, link, Offset.Fixed([.. rows.Select(row => row.Offset)]));

        int[] Counts() => [.. responses.Select(value => (int)value)];
    }

    private static Estimates Fit(Family family, MixedModelMethod? method, Row[] rows)
    {
        var spec = Specify(family, LinkOf(family), rows);
        var covariance = new double[Coefficients * Coefficients];
        if (method is null)
        {
            var fit = GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
            fit.Covariance.FlattenTo(covariance);
            return new(fit.Coefficients.AsReadOnlySpan().ToArray(), covariance);
        }

        // Each group has its own level and slope. Adaptive quadrature allows only one of them. Take the slope, which has units.
        var varying = new DesignMatrixBuilder(rows.Length);
        if (method != MixedModelMethod.AdaptiveQuadrature)
        {
            varying = varying.Intercept();
        }

        varying = varying.Continuous("x", [.. rows.Select(row => row.X)]);
        var groups = MixedOriginTests.Groups([.. rows.Select(row => row.Group)], "group");
        var mixed = GeneralizedLinearMixedModel.Fit(spec.WithVarying(groups, varying.Build()), method.Value, tolerance: 1e-8)
            .GetFitOrThrow();
        Assert.False(mixed.IsSingular);
        mixed.Covariance.FlattenTo(covariance);
        return new(mixed.Coefficients.AsReadOnlySpan().ToArray(), covariance);
    }

    private readonly record struct Row(double X, double Z, double Offset, int Group, double Response, int Trials = 1);

    private sealed record Estimates(double[] Values, double[] Covariance);

    // The coefficient of x falls by the shift and is then divided by the units. Nothing else changes, unless the covariances halve.
    private sealed record Change(Func<Family, Row[], Row[]> Apply)
    {
        public double Units { get; init; } = 1;
        public double Shift { get; init; }
        public bool Halves { get; init; }
        public Func<Family, MixedModelMethod?, bool> Applies { get; init; } = (_, _) => true;
    }
}
