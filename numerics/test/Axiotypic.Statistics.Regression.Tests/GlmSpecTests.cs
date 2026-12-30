// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class GlmSpecTests
{
    private static readonly MeanLink[] s_links = [MeanLink.Identity, MeanLink.Logit, MeanLink.Log];
    private static readonly VarianceLaw[] s_laws = [VarianceLaw.Constant, VarianceLaw.Binomial, VarianceLaw.Poisson];

    private static DesignMatrix Line() => new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2]).Build();

    private static Response[] Responses() =>
        [Response.Gaussian([1d, 2, 4]), Response.Binomial([1, 2, 3], [4, 4, 5]), Response.Poisson([1, 2, 4])];

    [Fact]
    public void EachResponseHasOneLinkAndOneLaw()
    {
        var design = Line();
        var responses = Responses();
        for (var family = 0; family < responses.Length; family++)
        {
            for (var link = 0; link < s_links.Length; link++)
            {
                for (var law = 0; law < s_laws.Length; law++)
                {
                    GlmSpec Create() => GlmSpec.Create(design, responses[family], s_links[link], s_laws[law]);
                    if (link != family)
                    {
                        Assert.Throws<ArgumentException>("link", Create);
                    }
                    else if (law != family)
                    {
                        Assert.Throws<ArgumentException>("variance", Create);
                    }
                    else
                    {
                        var spec = Create();
                        Assert.Same(s_links[link], spec.Link);
                        Assert.Same(s_laws[law], spec.Variance);
                    }
                }
            }

            var converted = GlmSpec.From(new RegressionSpec(design, responses[family], (Link)family));
            Assert.Equal((s_links[family], s_laws[family]), (converted.Link, converted.Variance));
        }

        Assert.Equal(["identity", "logit", "log"], s_links.Select(link => link.ToString()));
        Assert.Equal(["constant", "binomial", "poisson"], s_laws.Select(law => law.ToString()));
    }

    [Fact]
    public void ASpecificationKeepsItsParts()
    {
        var design = Line();
        var response = Response.Poisson([1, 2, 4]);
        var offset = Offset.LogExposure([1d, 2, 3]);
        var weights = ObservationWeights.Frequency([1, 0, 2]);
        var created = GlmSpec.Create(design, response, MeanLink.Log, VarianceLaw.Poisson, offset, weights);
        var converted = GlmSpec.From(new RegressionSpec(design, response, Link.Log, offset), weights);
        foreach (var spec in new[] { created, converted })
        {
            Assert.Same(design, spec.Design);
            Assert.Same(response, spec.Response);
            Assert.Same(offset, spec.Offset);
            Assert.Same(weights, spec.Weights);
            Assert.Empty(spec.Missing);
        }
    }

    [Fact]
    public void MistakesInTheArgumentsThrow()
    {
        var design = Line();
        var gaussian = Response.Gaussian([1d, 2, 4]);
        var regression = new RegressionSpec(design, gaussian, Link.Identity);
        var varying = regression.WithVarying(GroupIndex.Create(Series.Create([1, 2, 1], name: "g"), [1, 2]),
            new DesignMatrixBuilder(3).Intercept().Build());
        var two = ObservationWeights.Precision([1d, 2]);
        Assert.Throws<ArgumentException>("regression", () => GlmSpec.From(varying));
        Assert.Throws<ArgumentException>("weights", () => GlmSpec.From(regression, two));
        Assert.Throws<ArgumentException>("weights",
            () => GlmSpec.Create(design, gaussian, MeanLink.Identity, VarianceLaw.Constant, weights: two));
        Assert.Throws<ArgumentException>("response",
            () => GlmSpec.Create(design, Response.Gaussian([1d]), MeanLink.Identity, VarianceLaw.Constant));
        Assert.Throws<ArgumentException>("offset",
            () => GlmSpec.Create(design, gaussian, MeanLink.Identity, VarianceLaw.Constant, Offset.LogExposure([1d, 2, 3])));
        Assert.Throws<ArgumentNullException>("regression", () => GlmSpec.From(null!));
        Assert.Throws<ArgumentNullException>("design",
            () => GlmSpec.Create(null!, gaussian, MeanLink.Identity, VarianceLaw.Constant));
        Assert.Throws<ArgumentNullException>("response",
            () => GlmSpec.Create(design, null!, MeanLink.Identity, VarianceLaw.Constant));
        Assert.Throws<ArgumentNullException>("link", () => GlmSpec.Create(design, gaussian, null!, VarianceLaw.Constant));
        Assert.Throws<ArgumentNullException>("variance", () => GlmSpec.Create(design, gaussian, MeanLink.Identity, null!));
    }

    [Fact]
    public void MissingValuesOfEveryInputAreReportedOnce()
    {
        var x = Series.Create([0, double.NaN, 2], name: "x");
        var design = new DesignMatrixBuilder().Intercept().Continuous(x).Build();
        var y = Response.Gaussian(Series.Create([double.NaN, 2, 4], name: "y"));

        // The precision of a row can be one of its predictors.
        var weights = ObservationWeights.Combine(ObservationWeights.Frequency([1, 1, double.NaN]),
            ObservationWeights.Precision(Series.Create([1, double.NaN, 2], name: "x")));
        var spec = GlmSpec.Create(design, y, MeanLink.Identity, VarianceLaw.Constant, weights: weights);
        MissingObservation[] expected = [new("x", 1), new("y", 0), new("frequency", 2)];
        Assert.Equal(expected, spec.Missing);

        var failure = Assert.IsType<ExtendedGlmResult.Failure>(Glm.Fit(spec));
        Assert.Equal(ExtendedGlmError.MissingData, failure.Error);
        Assert.Equal(expected, failure.Missing);
        Assert.Null(failure.Iterations);
    }
}
