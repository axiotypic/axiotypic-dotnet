// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Fits fixed-effect specifications using the Numerics least-squares solvers.</summary>
public static class GeneralizedLinearModel
{
    internal static void RequireFixedEffects(RegressionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.Varying.Count != 0)
        {
            throw new ArgumentException("Use a mixed-model solver for varying coefficients.", nameof(spec));
        }
    }

    /// <summary>Dispatches by response family. Use FitGaussian, FitBinomial or FitPoisson for a typed result.</summary>
    public static FitResult<RegressionFit> Fit(RegressionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Response switch
        {
            PoissonResponse => FitPoisson(spec).Then<RegressionFit>(static fit => fit),
            BinomialResponse => FitBinomial(spec).Then<RegressionFit>(static fit => fit),
            _ => FitGaussian(spec).Then<RegressionFit>(static fit => fit),
        };
    }

    /// <summary>Fits a Bernoulli or grouped binomial response by iteratively reweighted least squares.</summary>
    /// <remarks>Tolerance bounds the largest change in a fitted log odds at a full Newton step.</remarks>
    public static FitResult<BinomialFit> FitBinomial(RegressionSpec spec, int maxIterations = 50, double tolerance = 1e-9)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not BinomialResponse)
        {
            throw new ArgumentException("Supply a binomial response with a logit link.", nameof(spec));
        }

        return CountSolver.Fit(spec, maxIterations, tolerance)
            .Then<BinomialFit>(solution => new BinomialFit(spec, solution));
    }

    /// <summary>Fits a log-linear Poisson model with optional exposure using Fisher scoring.</summary>
    /// <remarks>Tolerance bounds the largest full-step change in a fitted log mean.</remarks>
    public static FitResult<PoissonFit> FitPoisson(RegressionSpec spec, int maxIterations = 50, double tolerance = 1e-9)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not PoissonResponse)
        {
            throw new ArgumentException("Supply a Poisson response with a log link.", nameof(spec));
        }

        return CountSolver.Fit(spec, maxIterations, tolerance)
            .Then<PoissonFit>(solution => new PoissonFit(spec, solution));
    }

    /// <summary>Fits a Gaussian response with identity link, retaining the schema and observation order.</summary>
    /// <remarks>No row or aliased column is dropped.</remarks>
    public static FitResult<GaussianFit> FitGaussian(RegressionSpec spec)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not GaussianResponse response || spec.Link != Link.Identity)
        {
            throw new ArgumentException("Supply a Gaussian response with the identity link.", nameof(spec));
        }

        if (spec.Missing.Count != 0)
        {
            return new MissingData(spec.Missing);
        }

        var y = response.Values;
        if (spec.Offset is { } offset)
        {
            var adjusted = new double[y.Length];
            for (var i = 0; i < y.Length; i++)
            {
                adjusted[i] = y[i] - offset.Values[i];
                if (!double.IsFinite(adjusted[i]))
                {
                    throw new OverflowException($"The adjusted response overflowed at row {i}.");
                }
            }

            y = adjusted;
        }

        var design = spec.Design.AsTensorSpan();
        var intercept = spec.Design.Schema.Terms[0].Kind == TermKind.Intercept;
        LeastSquaresResult result;
        try
        {
            // Let the regression solver center the predictors when there is an intercept.
            // A constant-only fit has no predictor matrix, so solve its explicit column of ones.
            result = intercept && spec.Design.ColumnCount == 1
                ? LeastSquares.Solve(design, y)
                : MultipleLinearRegression.Fit(intercept ? design.Slice([0.., 1..]) : design, y, intercept);
        }
        catch (InvalidOperationException)
        {
            // Both solvers reject wide designs and numerically deficient QR factors.
            return new RankDeficient();
        }

        return new GaussianFit(spec, result);
    }
}
