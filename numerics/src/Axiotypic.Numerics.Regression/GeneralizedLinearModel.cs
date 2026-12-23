// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.Serialization;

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
    public static RegressionFit Fit(RegressionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Response switch
        {
            PoissonResponse => FitPoisson(spec),
            BinomialResponse => FitBinomial(spec),
            _ => FitGaussian(spec),
        };
    }

    /// <summary>Reads one saved fit to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The new fit gives the same predictions, intervals and coefficient tests as the original. It has no training
    /// rows, so <see cref="RegressionFit.Specification"/>, values for each row, comparisons with another fit and
    /// refits throw <see cref="InvalidOperationException"/>. Transform new rows with the schema of the new fit.
    /// </remarks>
    /// <typeparam name="TFit">The type of the fit, or <see cref="RegressionFit"/> to accept any of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown format or version, exceeds a limit, or
    /// holds a fit of another type.</exception>
    public static TFit Load<TFit>(Stream source, SavedFileLimits? limits = null) where TFit : RegressionFit =>
        FitFormat.Load<TFit>(source, limits ?? SavedFileLimits.Default);

    /// <summary>Fits a Bernoulli or grouped binomial response by iteratively reweighted least squares.</summary>
    /// <remarks>Tolerance bounds the largest change in a fitted log odds at a full Newton step.</remarks>
    public static BinomialFit FitBinomial(RegressionSpec spec, int maxIterations = 50, double tolerance = 1e-9)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not BinomialResponse)
        {
            throw new ArgumentException("Supply a binomial response with a logit link.", nameof(spec));
        }

        return new BinomialFit(spec, CountSolver.Fit(spec, maxIterations, tolerance));
    }

    /// <summary>Fits a log-linear Poisson model with optional exposure using Fisher scoring.</summary>
    /// <remarks>Tolerance bounds the largest full-step change in a fitted log mean.</remarks>
    public static PoissonFit FitPoisson(RegressionSpec spec, int maxIterations = 50, double tolerance = 1e-9)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not PoissonResponse)
        {
            throw new ArgumentException("Supply a Poisson response with a log link.", nameof(spec));
        }

        return new PoissonFit(spec, CountSolver.Fit(spec, maxIterations, tolerance));
    }

    /// <summary>Fits a Gaussian response with identity link, retaining the schema and observation order.</summary>
    /// <remarks>Inspect the status before accessing estimates. No row or aliased column is dropped.</remarks>
    public static GaussianFit FitGaussian(RegressionSpec spec)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not GaussianResponse response || spec.Link != Link.Identity)
        {
            throw new ArgumentException("Supply a Gaussian response with the identity link.", nameof(spec));
        }

        if (spec.Missing.Count != 0)
        {
            return new GaussianFit(spec, FitStatus.MissingData);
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
            return new GaussianFit(spec, FitStatus.RankDeficient);
        }

        return new GaussianFit(spec, result);
    }
}

/// <summary>The outcome of fitting a regression specification.</summary>
public enum FitStatus
{
    /// <summary>All coefficients have unique estimates. Residual degrees of freedom may be zero.</summary>
    Success,
    /// <summary>See the specification's missing input coordinates.</summary>
    MissingData,
    /// <summary>The design has more columns than observations or failed the numerical rank check.</summary>
    RankDeficient,
    /// <summary>A separating direction precludes a finite maximum, including a Poisson rate driven to zero.</summary>
    Separated,
    /// <summary>The iteration limit or numerical precision prevented a reliable fit.</summary>
    NotConverged,
}
