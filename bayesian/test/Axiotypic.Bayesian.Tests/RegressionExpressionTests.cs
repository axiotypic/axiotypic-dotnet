// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Modeling.Reference;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class RegressionExpressionTests
{
    [Fact]
    public void NumericalAndSymbolicMeansAndStackedContrastsAgree()
    {
        var spec = Example();
        var schema = spec.Design.Schema;
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, -2], name: "x")];
        var rows = schema.Transform(frame);
        var offset = Offset.Fixed([-1d, 3]);
        var contrast = Contrast.Stack(Contrast.Difference(rows, 0, 1), Contrast.ForColumn(schema.Columns[0]));
        var values = schema.BindCoefficients([1, 2]);
        Assert.Equal([4, 0], spec.PredictMean(rows, values, offset));
        Assert.Equal([8, 1], contrast.Evaluate(values));

        var model = new Model();
        var beta = model.Coefficients("beta", schema, new Normal(0, 1));
        var predictions = spec.PredictMean(rows, beta, offset);
        var restrictions = contrast.Evaluate(beta);
        model.AddLogDensity(Functions.Sum(predictions * restrictions));
        var gradient = new double[2];
        var density = model.Compile().Evaluate(values.AsReadOnlySpan(), gradient);

        // (a + 2b - 1) * 4b + (a - 2b + 3) * a plus the two standard normal log priors.
        Assert.Equal(32 - 2.5 - Math.Log(2 * Math.PI), density, 12);
        Assert.Equal([8, 28], gradient);
    }

    [Fact]
    public void ATrainingOffsetAndRowDeviationsEnterTheLikelihoodExactlyOnce()
    {
        var spec = Example();
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var sigma = model.Parameter("sigma", new HalfNormal(1));
        model.Observe("y", spec, beta, sigma, additionalPredictor: Expr.Constant([1, -1, 0]));
        var gradient = new double[3];
        var actual = model.Compile().Evaluate([1, 2, 0], gradient);

        // Effective y = [0, 5, 4]. Residuals = [1, 4, 1]. For log sigma the prior
        // and Jacobian derivatives cancel at sigma = 1, leaving 18 - 3.
        Assert.Equal((-3 * Math.Log(2 * Math.PI)) + Math.Log(2) - 12, actual, 12);
        Assert.Equal([5, -2, 15], gradient);
    }

    [Fact]
    public void SchemaAndMissingValueChecksHappenBeforeRegisteringTheLikelihood()
    {
        var spec = Example();
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var other = Example();
        Assert.Throws<ArgumentException>(() => other.PredictMean(beta));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(spec.Design, beta));
        Assert.Throws<ArgumentException>(() => Contrast.ForTerm(other.Design.Schema.Terms[1]).Evaluate(beta));
        Assert.Throws<ArgumentException>(() => model.Observe("y", spec, beta, 1, Expr.Constant([1, 2])));
        var missing = new RegressionSpec(spec.Design, Response.Gaussian([1d, double.NaN, 2]), Link.Identity);
        var error = Assert.Throws<ArgumentException>(() => model.Observe("y", missing, beta, 1));
        Assert.Contains("'response' at row 1", error.Message, StringComparison.Ordinal);
        var offsets = Offset.Fixed([1d, 0, double.NaN]);
        error = Assert.Throws<ArgumentException>(() => spec.PredictMean(spec.Design, beta, offsets));
        Assert.Contains("'offset' at row 2", error.Message, StringComparison.Ordinal);

        model.Observe("y", spec, beta, 1);
        var gradient = new double[2];
        model.Compile().Evaluate(GaussianExample.PosteriorMean, gradient);
        Assert.Equal([0, 0], gradient);
    }

    private static RegressionSpec Example()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();
        return new RegressionSpec(design, Response.Gaussian([2d, 3, 6]), Link.Identity, Offset.Fixed([1d, -1, 2]));
    }
}
