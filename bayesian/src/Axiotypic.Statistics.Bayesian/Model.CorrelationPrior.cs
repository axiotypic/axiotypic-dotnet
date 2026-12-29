// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    private void CheckCorrelation(string name, int order)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(order, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(order, 46340); // order * order must fit an Int32.
        CheckAvailable(name);
        CheckAvailable($"{name}.logits");
    }

    /// <summary>Declares a joint LKJ prior and records the ordinary pairwise correlations.</summary>
    /// <remarks>
    /// <para>
    /// For three variables, sampling the three correlations independently could produce
    /// an impossible combination. The LKJ prior draws them together. The variable named
    /// by <paramref name="name"/> holds ordinary correlations, which range from −1 to 1.
    /// </para>
    /// Coordinates are logits of (1 + partial correlation) / 2 in strict lower-triangle row order.</remarks>
    public CorrelationExpr CorrelationMatrix(string name, int order, CorrelationPrior prior)
    {
        ArgumentNullException.ThrowIfNull(prior);
        CheckCorrelation(name, order);

        // Lewandowski, Kurowicka and Joe (2009), doi:10.1016/j.jmva.2009.04.008.
        // The vine construction gives independent symmetric beta variables with column-dependent shape.
        var size = order * (order - 1) / 2;
        var shapes = new double[size];
        var constants = new double[size];
        for (var j = 0; j < order - 1; j++)
        {
            var alpha = prior.Eta + (0.5 * (order - j - 2));
            var normalizer = PartialCorrelation.LogNormalizer(alpha);
            for (var i = j + 1; i < order; i++)
            {
                var k = (i * (i - 1) / 2) + j;
                shapes[k] = alpha;
                constants[k] = normalizer;
            }
        }

        var t = Declare($"{name}.logits", new Dimension("partial", size), Support.Real);
        var partials = Expr.Unary(Operation.PartialCorrelation, t);
        var logResidualSquared = Expr.Unary(Operation.LogSechSquaredHalf, t);
        // The density in t includes the logit Jacobian exactly once.
        AddPrior(Functions.Sum(Expr.Constant(constants) + Expr.Constant(shapes) * logResidualSquared));

        // On the matrix itself the determinant is the product of the squared residuals.
        // Each partial contributes 1 / B(1/2, alpha), without the logit's extra factor of 1/2.
        var logConstant = constants.Sum(x => x + Math.Log(2));
        var density = logConstant + (prior.Eta - 1) * Functions.Sum(logResidualSquared);
        _priors.Add(new(density, PartialShapes: shapes, CorrelationName: name));

        var residuals = Functions.Exp(0.5 * logResidualSquared);
        var lower = new Expr[order][];
        var correlations = new Expr[size];
        var index = 0;
        for (var i = 0; i < order; i++)
        {
            lower[i] = new Expr[i + 1];
            Expr remaining = 1;
            for (var j = 0; j < i; j++)
            {
                lower[i][j] = remaining * Functions.Gather(partials, [index]);
                remaining *= Functions.Gather(residuals, [index]);
                var rho = lower[i][0] * lower[j][0];
                for (var k = 1; k <= j; k++)
                {
                    rho += lower[i][k] * lower[j][k];
                }

                correlations[index++] = rho;
            }

            lower[i][i] = remaining;
        }

        var packed = Deterministic(name, Functions.Concat(correlations), new Dimension("correlation", size));
        return new CorrelationExpr(lower, packed);
    }
}
