// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics.Regression;

/// <summary>Fits fixed-effect specifications.</summary>
/// <remarks>
/// Gaussian fits solve one least-squares problem. Binomial and Poisson fits use iteratively reweighted least squares.
/// </remarks>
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
    public static FitResult<RegressionFit> Fit(RegressionSpec spec) => FitCore(spec, correct: true);

    // Without the correction, a Gaussian fit has one number for each coefficient, however many digits that loses. With it, the
    // fit has two if rounding could move the fitted values by more than is allowed.
    internal static FitResult<RegressionFit> FitCore(RegressionSpec spec, bool correct, bool? restore = null,
        double allowed = RegressionFit.LargestMovement, FitRecord? record = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var maxIterations = record?.Count?.MaxIterations ?? CountFitOptions.DefaultIterations;
        var tolerance = record?.Count?.Tolerance ?? CountFitOptions.DefaultTolerance;
        return spec.Response switch
        {
            PoissonResponse => FitPoissonCore(spec, maxIterations, tolerance, record).Then<RegressionFit>(static fit => fit),
            BinomialResponse => FitBinomialCore(spec, maxIterations, tolerance, record).Then<RegressionFit>(static fit => fit),
            GaussianResponse => FitGaussianCore(spec, correct, restore, allowed).Then<RegressionFit>(static fit => fit),
        };
    }

    /// <summary>Fits a design whose columns can be combinations of each other, to estimate the contrasts that have one value.</summary>
    /// <remarks>
    /// <para>
    /// The other methods refuse such a design, unless rounding hides the combination. Then they can return coefficients that
    /// have no meaning. This fit has no coefficients. It uses the independent columns that <see cref="DesignRank.Find"/>
    /// reports. If every column is independent, its estimates are those of <see cref="Fit"/>.
    /// </para>
    /// <para>
    /// The result is <see cref="RankDeficient"/> if every column is zero, or if the solver refuses the independent columns.
    /// The limit of the solver grows with the number of rows. With n rows it can refuse columns that differ by less than
    /// about n × 2e-16 of their size. The fit keeps the first independent columns, so it can succeed if you add the columns
    /// in another order.
    /// </para>
    /// <para>
    /// Count models use the default iteration limit and tolerance. To change them, build the design without the columns in
    /// <see cref="DesignRank.AliasedColumns"/>, and call <see cref="FitBinomial(RegressionSpec,int,double)"/>
    /// or <see cref="FitPoisson(RegressionSpec,int,double)"/>.
    /// </para>
    /// </remarks>
    /// <param name="spec">The specification, without varying coefficients.</param>
    /// <param name="rankTolerance">The tolerance for the columns and the contrasts. See <see cref="DesignRank.Find"/>.</param>
    /// <exception cref="ArgumentException">The specification has varying coefficients.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is not between 0 and 1.</exception>
    public static FitResult<EstimableFit> FitEstimable(RegressionSpec spec,
        double rankTolerance = DesignRank.DefaultTolerance)
    {
        RequireFixedEffects(spec);
        if (rankTolerance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(rankTolerance));
        }

        if (spec.Missing.Count != 0)
        {
            return new MissingData(spec.Missing);
        }

        var rank = DesignRank.Find(spec.Design, rankTolerance);
        return rank.Rank == 0 ? new RankDeficient()
            : Fit(rank.Reduce(spec)).Then<EstimableFit>(fit => new EstimableFit(spec, rank, fit));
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
    /// <exception cref="ArgumentException">The response is not binomial, or a row has no trials.</exception>
    public static FitResult<BinomialFit> FitBinomial(RegressionSpec spec,
        int maxIterations = CountFitOptions.DefaultIterations, double tolerance = CountFitOptions.DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return FitBinomialCore(spec, maxIterations, tolerance, null);
    }

    /// <summary>Fits the binomial response and records the controls and outcome, including rejected fits.</summary>
    public static RecordedFit<BinomialFit> FitBinomial(RegressionSpec spec, CountFitOptions options)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        var record = new FitRecord(spec, options);
        return new(FitBinomialCore(spec, options.MaxIterations, options.Tolerance, record), record);
    }

    private static FitResult<BinomialFit> FitBinomialCore(RegressionSpec spec, int maxIterations, double tolerance,
        FitRecord? record)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not BinomialResponse)
        {
            throw new ArgumentException("Supply a binomial response with a logit link.", nameof(spec));
        }

        return CountSolver.Fit(spec, maxIterations, tolerance, record)
            .Then<BinomialFit>(solution => new BinomialFit(spec, solution));
    }

    /// <summary>Fits a log-linear Poisson model with optional exposure using Fisher scoring.</summary>
    /// <remarks>Tolerance bounds the largest full-step change in a fitted log mean.</remarks>
    public static FitResult<PoissonFit> FitPoisson(RegressionSpec spec,
        int maxIterations = CountFitOptions.DefaultIterations, double tolerance = CountFitOptions.DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return FitPoissonCore(spec, maxIterations, tolerance, null);
    }

    /// <summary>Fits the Poisson response and records the controls and outcome, including rejected fits.</summary>
    public static RecordedFit<PoissonFit> FitPoisson(RegressionSpec spec, CountFitOptions options)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        var record = new FitRecord(spec, options);
        return new(FitPoissonCore(spec, options.MaxIterations, options.Tolerance, record), record);
    }

    private static FitResult<PoissonFit> FitPoissonCore(RegressionSpec spec, int maxIterations, double tolerance,
        FitRecord? record)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not PoissonResponse)
        {
            throw new ArgumentException("Supply a Poisson response with a log link.", nameof(spec));
        }

        return CountSolver.Fit(spec, maxIterations, tolerance, record)
            .Then<PoissonFit>(solution => new PoissonFit(spec, solution));
    }

    /// <summary>Fits a Gaussian response with identity link, retaining the schema and observation order.</summary>
    /// <remarks>
    /// No row or aliased column is dropped. With an intercept, the result is <see cref="RankDeficient"/> if another
    /// column is constant apart from rounding.
    /// </remarks>
    public static FitResult<GaussianFit> FitGaussian(RegressionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return FitGaussianCore(spec, correct: true);
    }

    private static FitResult<GaussianFit> FitGaussianCore(RegressionSpec spec, bool correct, bool? restore = null,
        double allowed = RegressionFit.LargestMovement)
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
        double[]? removed = null;
        var isNoise = false;
        if (spec.Offset is { } offset)
        {
            removed = new double[y.Length];
            var adjusted = new double[y.Length];
            for (var i = 0; i < y.Length; i++)
            {
                (adjusted[i], removed[i]) = SubtractOffset(y[i], offset.Values[i]);
                if (!double.IsFinite(adjusted[i]))
                {
                    throw new OverflowException($"The adjusted response overflowed at row {i}.");
                }
            }

            isNoise = restore is null && IsNoise(removed, y, offset.Values);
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
                ? LeastSquares.SolveMean(design, y, removed, restore, isNoise)
                : LeastSquares.CreateFor<double, double>(intercept ? design.Slice([0.., 1..]) : design, y, intercept)
                    .Fit<double>(y, correct, removed, restore, isNoise, allowed);
        }
        catch (InvalidOperationException)
        {
            // Both solvers reject wide designs and numerically deficient QR factors.
            return new RankDeficient();
        }

        return new GaussianFit(spec, result);
    }

    // The error of a subtraction is a double (Knuth's TwoSum).
    internal static (double Difference, double Removed) SubtractOffset(double response, double offset)
    {
        var difference = response - offset;
        var subtracted = response - difference;
        return (difference, (response - (difference + subtracted)) + (subtracted - offset));
    }

    // Few decimal numbers have an exact double, so subtracting an offset often removes something from data that are on a line.
    // Nothing in the numbers proves that this is only noise, so it has to pass two tests.
    // - It is within eight rounding steps of its own response. A large part that all offsets share can remove far more.
    // - It is tiny next to the differences between the responses and between the offsets. The limit is half of the digits of a
    //   double. A whole number near 2⁵² has a rounding step of one, so there the first test alone would accept a real fraction.
    //   If all responses or all offsets are the same, only the others count.
    private static bool IsNoise(ReadOnlySpan<double> removed, ReadOnlySpan<double> response, ReadOnlySpan<double> offset)
    {
        const double Steps = 8 * DoubleConstants.MachineEpsilon;
        const double Digits = 1 << 26;
        for (var i = 0; i < removed.Length; i++)
        {
            if (Math.Abs(removed[i]) > Steps * Math.Abs(response[i]))
            {
                return false;
            }
        }

        return Math.Abs(TensorPrimitives.MaxMagnitude(removed)) * Digits <= Math.Min(GetRange(response), GetRange(offset));

        static double GetRange(ReadOnlySpan<double> values)
        {
            var (smallest, largest) = (TensorPrimitives.Min(values), TensorPrimitives.Max(values));
            return smallest == largest ? double.PositiveInfinity : largest - smallest;
        }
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
