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

    /// <summary>Fits a design in which some columns can be combinations of others, to estimate what the data determine.</summary>
    /// <remarks>
    /// <para>
    /// The data do not determine every coefficient of such a design. The other methods refuse it, unless rounding hides
    /// the combination. Then they can return coefficients that have no meaning. The fit that this one returns has no
    /// coefficients. It estimates and tests the contrasts that the data determine, and refuses the others. If every
    /// column is independent, the estimates are those of <see cref="Fit"/>.
    /// </para>
    /// <para>
    /// The fit treats each column that <see cref="DesignRank"/> reports as an exact combination of the others, even if it
    /// is one only within the tolerance.
    /// </para>
    /// <para>
    /// The result is <see cref="RankDeficient"/> if every column is zero. It is also <see cref="RankDeficient"/> if the
    /// solver finds that the columns which <see cref="DesignRank"/> keeps are too close to dependent. The solver's limit
    /// grows with the number of rows, and does not use the tolerance. The fit keeps the first independent columns, so it
    /// can succeed if you add the columns in another order.
    /// </para>
    /// <para>
    /// Count models use the default iteration limit and tolerance. To change them, build the design without the columns
    /// in <see cref="DesignRank.AliasedColumns"/>, and call <see cref="FitBinomial"/> or <see cref="FitPoisson"/>.
    /// </para>
    /// </remarks>
    /// <param name="spec">A specification without varying coefficients.</param>
    /// <param name="rankTolerance">
    /// Decides which columns are combinations of others, as in <see cref="DesignRank.Create"/>.
    /// </param>
    /// <exception cref="ArgumentException">The specification has varying coefficients.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is not between 0 and 1, exclusive.</exception>
    /// <exception cref="OverflowException">
    /// A value is outside the range of a double. It can be a coefficient that no caller sees, if a column is extremely
    /// small beside the response.
    /// </exception>
    public static FitResult<EstimableFit> FitEstimable(RegressionSpec spec, double rankTolerance = DesignRank.DefaultTolerance)
    {
        RequireFixedEffects(spec);
        if (rankTolerance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(rankTolerance));
        }

        return spec.Missing.Count != 0 ? new MissingData(spec.Missing) : EstimableFit.Create(spec, rankTolerance);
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
    /// <remarks>
    /// No row or aliased column is dropped. With an intercept, the result is <see cref="RankDeficient"/> if another
    /// column is constant apart from rounding.
    /// </remarks>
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
        if (intercept && HasNearlyConstantColumn(spec.Design))
        {
            return new RankDeficient();
        }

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

    // With an intercept, the solver subtracts an origin from a column whose values are close together, and scales what
    // is left to about one. If only rounding is left, the rank check then sees an ordinary column. So compare the range
    // of each column with the size of its values first. Eight rounding steps cover a total of about ten shares.
    private static bool HasNearlyConstantColumn(DesignMatrix design)
    {
        const double Tolerance = 8 * DoubleConstants.MachineEpsilon;
        for (var j = 1; j < design.ColumnCount; j++)
        {
            var smallest = design[0, j];
            var largest = smallest;
            for (var i = 1; i < design.RowCount; i++)
            {
                smallest = Math.Min(smallest, design[i, j]);
                largest = Math.Max(largest, design[i, j]);
            }

            if (largest - smallest <= Tolerance * Math.Max(Math.Abs(smallest), Math.Abs(largest)))
            {
                return true;
            }
        }

        return false;
    }
}
