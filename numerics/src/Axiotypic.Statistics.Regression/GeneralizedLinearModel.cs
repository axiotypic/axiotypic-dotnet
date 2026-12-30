// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Fits regression models whose coefficients are shared by all observations.</summary>
/// <remarks>
/// <para>
/// A specification pairs a response with a design matrix, one row per observation and one column per
/// coefficient. The linear predictor adds the products of column values and coefficients, plus any known
/// offset. It models a mean for Gaussian data, log odds for binomial data or a log mean for Poisson data.
/// For coefficients that vary by group, use <see cref="GeneralizedLinearMixedModel"/>.
/// </para>
/// Gaussian fits use least squares. Binomial and Poisson fits repeatedly solve weighted least-squares
/// problems, updating the weights as the fitted means change. See
/// <see href="https://doi.org/10.2307/2344614">Nelder and Wedderburn (1972)</see>.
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

    /// <summary>Fits the model that the response family specifies, with the default solver settings.</summary>
    /// <param name="spec">A Gaussian, binomial or Poisson model without varying coefficients.</param>
    /// <returns>A fit or the reason the data could not be fitted. Missing inputs give a failure.</returns>
    /// <remarks>
    /// Use <see cref="FitGaussian"/> for Gaussian prediction intervals, or the typed binomial and Poisson methods
    /// to control the iteration limit. To handle missing data, dependent columns or a solver failure, inspect the
    /// result before calling <see cref="FitResult{TFit}.GetFitOrThrow"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">A coefficient varies by group or a binomial row has no trials.</exception>
    /// <example>
    /// In F#, pass <c>Fit</c> to <c>List.map</c> to fit several specifications. The first model estimates
    /// one average score. The second lets the average change with x. Their ranks count the independent columns, 1 and 2.
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    /// open Axiotypic.Statistics.Regression
    /// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
    ///
    /// let x = Series.Create([| 0.; 1.; 2. |], name = "x")
    /// let y = Series.Create([| 1.; 4.; 4. |], name = "score")
    /// let models = [ Gaussian(y).On(Intercept); Gaussian(y).On(Intercept + Effect x) ]
    /// let results = models |&gt; List.map GeneralizedLinearModel.Fit
    ///
    /// let describe (result: FitResult&lt;RegressionFit&gt;) =
    ///     match result.Value with
    ///     | :? RegressionFit as fit -&gt; $"Model rank {fit.Rank}"
    ///     | :? MissingData as missing -&gt; $"Missing inputs: {missing.Observations.Count}"
    ///     | _ -&gt; string result
    ///
    /// let reports = List.map describe results
    /// </code>
    /// </example>
    public static FitResult<RegressionFit> Fit(RegressionSpec spec) => FitCore(spec, correct: true);

    /// <inheritdoc cref="Fit(RegressionSpec)"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public static FitResult<RegressionFit> Fit(RegressionSpec spec, CancellationToken cancellationToken) =>
        FitCore(spec, correct: true, cancellation: new(cancellationToken));

    // Without the correction, a Gaussian fit has one number for each coefficient, however many digits that loses. With it, the
    // fit has two if rounding could move the fitted values by more than is allowed.
    // A Gaussian fit refuses columns that are combinations of others apart from rounding. A new design needs that check. Leave it
    // out if an earlier fit accepted the same columns, or if the caller of FitEstimable chose to keep them.
    internal static FitResult<RegressionFit> FitCore(RegressionSpec spec, bool correct, bool? restore = null,
        double allowed = RegressionFit.LargestMovement, bool checkColumns = true, FitRecord? record = null,
        FitCancellation cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellation.Check();
        var maxIterations = record?.Count?.MaxIterations ?? CountFitOptions.DefaultIterations;
        var tolerance = record?.Count?.Tolerance ?? CountFitOptions.DefaultTolerance;
        return spec.Response switch
        {
            PoissonResponse => FitPoissonCore(spec, maxIterations, tolerance, record, cancellation)
                .Then<RegressionFit>(static fit => fit),
            BinomialResponse => FitBinomialCore(spec, maxIterations, tolerance, record, cancellation)
                .Then<RegressionFit>(static fit => fit),
            GaussianResponse => FitGaussianCore(spec, correct, restore, allowed, checkColumns, cancellation)
                .Then<RegressionFit>(static fit => fit),
        };
    }

    /// <summary>Fits a design whose columns can be combinations of each other, to estimate the contrasts that have one value.</summary>
    /// <remarks>
    /// <para>
    /// For example, an intercept and an indicator for each of two groups give three columns, but the two
    /// indicators add up to the intercept. Many sets of coefficients give the same two group means. Their
    /// difference is estimable because every such set gives the same difference.
    /// </para>
    /// <para>
    /// The other methods refuse such a design. Rounding can hide a combination from
    /// <see cref="FitPoisson(RegressionSpec,int,double)"/> and <see cref="FitBinomial(RegressionSpec,int,double)"/>,
    /// and then their coefficients have no meaning. This fit has no coefficients. It uses the
    /// independent columns that <see cref="DesignRank.Find"/> reports. If every column is independent, its estimates are those
    /// of <see cref="Fit(RegressionSpec)"/>. With a smaller tolerance, it also fits Gaussian designs that
    /// <see cref="FitGaussian"/> refuses.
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
    /// <exception cref="ArgumentException">The specification has varying coefficients or a binomial row has no trials.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is outside the open interval (0, 1).</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var design = new DesignMatrixBuilder().Intercept()
    ///     .Continuous("A", [1d, 1, 0, 0])
    ///     .Continuous("B", [0d, 0, 1, 1]).Build();
    /// var spec = new RegressionSpec(design, Response.Gaussian([1d, 3, 4, 6]), Link.Identity);
    /// var fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow();
    /// var gap = Contrast.Linear(design.Schema, [0, -1, 1], "B minus A");
    /// double difference = fit.Estimate(gap)[0].Estimate; // 5 - 2 = 3
    /// </code>
    /// </example>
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
            : FitCore(rank.Reduce(spec), correct: true, checkColumns: false)
                .Then<EstimableFit>(fit => new EstimableFit(spec, rank, fit));
    }

    /// <summary>Reads one saved fit to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The new fit calculates predictions, intervals and coefficient tests from exactly the same numbers as the
    /// original. The last digits of a result can still depend on the processor, the operating system and the version of
    /// .NET, as they do without a file.
    /// <para>The new fit has no training rows, so <see cref="RegressionFit.Specification"/>, values for each row,
    /// comparisons with another fit and refits throw <see cref="InvalidOperationException"/>. Transform new rows with
    /// the schema of the new fit.</para>
    /// </remarks>
    /// <typeparam name="TFit">The type of the fit, or <see cref="RegressionFit"/> to accept any of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown format or version, exceeds a limit, or
    /// holds a fit of another type.</exception>
    /// <example>
    /// In F#, a type argument selects the expected fit. Rewind the stream before loading and transform
    /// the new rows with the loaded schema. The file stores the line but omits the original observations.
    /// <code language="fsharp">
    /// open System.IO
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    /// open Axiotypic.Statistics.Regression
    /// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
    ///
    /// let x = Series.Create([| 0.; 1.; 2. |], name = "x")
    /// let y = Series.Create([| 1.; 4.; 4. |], name = "score")
    /// let spec = Gaussian(y).On(Intercept + Effect x)
    /// let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
    ///
    /// let reload (original: GaussianFit) =
    ///     use stream = new MemoryStream()
    ///     original.Save stream
    ///     stream.Position &lt;- 0L
    ///     GeneralizedLinearModel.Load&lt;GaussianFit&gt; stream
    ///
    /// let loaded = reload fit
    /// let next = DataFrame()
    /// next.Add(Series.Create([| 1.5 |], name = "x"))
    /// let prediction = loaded.PredictMean(loaded.Schema.Transform next)[0] // 3.75
    /// </code>
    /// </example>
    public static TFit Load<TFit>(Stream source, SavedFileLimits? limits = null) where TFit : RegressionFit =>
        FitFormat.Load<TFit>(source, limits ?? SavedFileLimits.Default);

    /// <summary>Fits a Bernoulli or grouped binomial response by iteratively reweighted least squares.</summary>
    /// <remarks>
    /// <para>
    /// The model fits log odds, <c>log(p / (1 - p))</c>, where p is the probability of success on one trial.
    /// A coefficient for a simple numeric predictor is the change in log odds for a one-unit increase with the
    /// other columns and offset fixed. Exponentiate it to get the odds ratio.
    /// </para>
    /// <para>The solver stops when a full Newton step changes every fitted log odds value by at most the tolerance.</para>
    /// <para>See sections 2.1 and 3.3 of
    /// <see href="https://doi.org/10.2307/2344614">Nelder and Wedderburn (1972)</see>.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">Wrong family, varying coefficients or a row with no trials.</exception>
    /// <param name="spec">Successes and trial counts, with one trial per row for binary data.</param>
    /// <param name="maxIterations">Maximum number of scoring steps. The default is 50.</param>
    /// <param name="tolerance">Stopping tolerance on the linear predictor scale. The default is 1e-9.</param>
    /// <returns>A fit or a failure such as <see cref="Separated"/> or <see cref="NotConverged"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The iteration limit is below one or the tolerance is outside
    /// the open interval (0, 1).</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var hits = Series.Create([2, 3, 4], name: "hits");
    /// var spec = Binomial(hits, 5).On(Intercept);
    /// var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
    /// double probability = fit.FittedValues[0]; // 9 successes in 15 trials, so 0.6
    /// double expected = 5 * probability;        // 3 successes per row on average
    /// </code>
    /// </example>
#pragma warning disable RS0027 // The longer overload requires a token in place of the first optional setting.
    public static FitResult<BinomialFit> FitBinomial(RegressionSpec spec,
        int maxIterations = CountFitOptions.DefaultIterations, double tolerance = CountFitOptions.DefaultTolerance) =>
        FitBinomial(spec, CancellationToken.None, maxIterations, tolerance);
#pragma warning restore RS0027

    /// <inheritdoc cref="FitBinomial(RegressionSpec,int,double)"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    // Prefer the original overload when a caller passes the default literal for maxIterations.
    [OverloadResolutionPriority(-1)]
#pragma warning disable RS0026 // A call must supply the token to select this set of optional settings.
    public static FitResult<BinomialFit> FitBinomial(RegressionSpec spec, CancellationToken cancellationToken,
        int maxIterations = CountFitOptions.DefaultIterations, double tolerance = CountFitOptions.DefaultTolerance)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(spec);
        return FitBinomialCore(spec, maxIterations, tolerance, null, new(cancellationToken));
    }

    /// <summary>Fits the binomial response and records the controls and outcome, including rejected fits.</summary>
    public static RecordedFit<BinomialFit> FitBinomial(RegressionSpec spec, CountFitOptions options) =>
        FitBinomial(spec, options, CancellationToken.None);

    /// <inheritdoc cref="FitBinomial(RegressionSpec,CountFitOptions)"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation. No record is returned.</exception>
    public static RecordedFit<BinomialFit> FitBinomial(RegressionSpec spec, CountFitOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        var record = new FitRecord(spec, options);
        return new(FitBinomialCore(spec, options.MaxIterations, options.Tolerance, record, new(cancellationToken)), record);
    }

    private static FitResult<BinomialFit> FitBinomialCore(RegressionSpec spec, int maxIterations, double tolerance,
        FitRecord? record, FitCancellation cancellation)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not BinomialResponse)
        {
            throw new ArgumentException("Supply a binomial response with a logit link.", nameof(spec));
        }

        return CountSolver.Fit(spec, maxIterations, tolerance, record, cancellation)
            .Then<BinomialFit>(solution => new BinomialFit(spec, solution));
    }

    /// <summary>Fits a log-linear Poisson model with optional exposure using Fisher scoring.</summary>
    /// <remarks>
    /// <para>
    /// The logarithm of the expected count is the linear predictor. With a log exposure offset the expected
    /// count equals exposure times the fitted rate. Doubling the exposure doubles the expected count when the
    /// predictors stay fixed. The model assumes that the conditional variance equals the conditional mean.
    /// </para>
    /// <para>The solver stops when a full scoring step changes every fitted log mean by at most the tolerance.</para>
    /// <para>See sections 2.1 and 3.2 of
    /// <see href="https://doi.org/10.2307/2344614">Nelder and Wedderburn (1972)</see>.</para>
    /// </remarks>
    /// <param name="spec">Event counts, predictors and any fixed offset or log exposure.</param>
    /// <param name="maxIterations">Maximum number of scoring steps. The default is 50.</param>
    /// <param name="tolerance">Stopping tolerance on the linear predictor scale. The default is 1e-9.</param>
    /// <returns>A fit or a failure such as <see cref="Separated"/> or <see cref="NotConverged"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The iteration limit is below one or the tolerance is outside
    /// the open interval (0, 1).</exception>
    /// <exception cref="ArgumentException">Wrong family or varying coefficients.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var calls = Series.Create([2, 7, 3], name: "calls");
    /// var hours = Offset.LogExposure([1d, 2, 1]);
    /// var spec = Poisson(calls).On(Intercept, offset: hours);
    /// var fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
    /// double rate = System.Math.Exp(fit.Coefficients[0]); // 12 calls in 4 hours, so 3 per hour
    /// double count = fit.FittedValues[1];                // 6 calls in 2 hours
    /// </code>
    /// </example>
#pragma warning disable RS0027 // The longer overload requires a token in place of the first optional setting.
    public static FitResult<PoissonFit> FitPoisson(RegressionSpec spec,
        int maxIterations = CountFitOptions.DefaultIterations, double tolerance = CountFitOptions.DefaultTolerance) =>
        FitPoisson(spec, CancellationToken.None, maxIterations, tolerance);
#pragma warning restore RS0027

    /// <inheritdoc cref="FitPoisson(RegressionSpec,int,double)"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    // Prefer the original overload when a caller passes the default literal for maxIterations.
    [OverloadResolutionPriority(-1)]
#pragma warning disable RS0026 // A call must supply the token to select this set of optional settings.
    public static FitResult<PoissonFit> FitPoisson(RegressionSpec spec, CancellationToken cancellationToken,
        int maxIterations = CountFitOptions.DefaultIterations, double tolerance = CountFitOptions.DefaultTolerance)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(spec);
        return FitPoissonCore(spec, maxIterations, tolerance, null, new(cancellationToken));
    }

    /// <summary>Fits the Poisson response and records the controls and outcome, including rejected fits.</summary>
    public static RecordedFit<PoissonFit> FitPoisson(RegressionSpec spec, CountFitOptions options) =>
        FitPoisson(spec, options, CancellationToken.None);

    /// <inheritdoc cref="FitPoisson(RegressionSpec,CountFitOptions)"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation. No record is returned.</exception>
    public static RecordedFit<PoissonFit> FitPoisson(RegressionSpec spec, CountFitOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        var record = new FitRecord(spec, options);
        return new(FitPoissonCore(spec, options.MaxIterations, options.Tolerance, record, new(cancellationToken)), record);
    }

    private static FitResult<PoissonFit> FitPoissonCore(RegressionSpec spec, int maxIterations, double tolerance,
        FitRecord? record, FitCancellation cancellation)
    {
        RequireFixedEffects(spec);
        if (spec.Response is not PoissonResponse)
        {
            throw new ArgumentException("Supply a Poisson response with a log link.", nameof(spec));
        }

        return CountSolver.Fit(spec, maxIterations, tolerance, record, cancellation)
            .Then<PoissonFit>(solution => new PoissonFit(spec, solution));
    }

    /// <summary>Fits a Gaussian response with identity link, retaining the schema and observation order.</summary>
    /// <remarks>
    /// <para>
    /// The model predicts the mean response directly. Each residual is the observation minus its fitted mean.
    /// With an intercept and one predictor, the intercept is the fitted mean at zero and the slope is the change
    /// per unit of the predictor, holding any offset at zero. Include the intercept explicitly in a formula.
    /// </para>
    /// <para>
    /// The estimates minimize the sum of squared residuals. See section 2.2 of
    /// <see href="https://grodri.github.io/glms/notes/c2.pdf">Rodríguez (2007)</see>.
    /// </para>
    /// <para>
    /// No row or aliased column is dropped. The result is <see cref="RankDeficient"/> if a column is a combination of the
    /// columns before it, apart from rounding. <see cref="RankDeficient.AliasedColumn"/> names it. The rule is that of
    /// <see cref="DesignRank.Find"/> with its default tolerance.
    /// </para>
    /// <para>
    /// The rule also refuses two kinds of independent columns. In the first, the values are very close together for their size
    /// and there is an intercept. An example is .NET ticks that span less than about 44 ms, or Unix time that spans less than
    /// about 1.2 ms. Subtract the first value from each. The second is a start beside an end time, if the standard deviation of
    /// the duration is below about 13 ms in .NET ticks or 0.35 ms in Unix time. Use the duration instead of the end time.
    /// </para>
    /// <para>
    /// The solver has a limit of its own, which grows with the number of rows. With n rows it can refuse columns that differ by
    /// less than about n × 2e-16 of their size. Then no column is named.
    /// </para>
    /// </remarks>
    /// <param name="spec">A Gaussian response with an identity link and no varying coefficients.</param>
    /// <returns>A fit, <see cref="MissingData"/> or <see cref="RankDeficient"/>.</returns>
    /// <exception cref="ArgumentException">The family, link or varying coefficients are incompatible.</exception>
    /// <exception cref="OverflowException">An adjusted response or fitted mean overflows.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var hours = Series.Create([0d, 1, 2], name: "hours");
    /// var scores = Series.Create([1d, 4, 4], name: "score");
    /// var spec = Gaussian(scores).On(Intercept + hours);
    /// var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
    /// double start = fit.Coefficients[0];  // 1.5 points at zero hours
    /// double slope = fit.Coefficients[1];  // 1.5 additional points per hour
    /// double mean = fit.FittedValues[1];   // 3 points at one hour
    /// double error = fit.Residuals[1];     // 4 - 3 = 1 point
    /// </code>
    /// </example>
    public static FitResult<GaussianFit> FitGaussian(RegressionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return FitGaussianCore(spec, correct: true);
    }

    private static FitResult<GaussianFit> FitGaussianCore(RegressionSpec spec, bool correct, bool? restore = null,
        double allowed = RegressionFit.LargestMovement, bool checkColumns = true, FitCancellation cancellation = default)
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

        cancellation.Check();
        var design = spec.Design.AsTensorSpan();
        var intercept = spec.Design.Schema.Terms[0].Kind == TermKind.Intercept;
        LeastSquaresResult result;
        try
        {
            if (intercept && spec.Design.ColumnCount == 1)
            {
                // A constant-only fit has no predictor matrix, so solve its explicit column of ones.
                result = LeastSquares.SolveMean(design, y, removed, restore, isNoise);
            }
            else
            {
                // Let the regression solver center the predictors when there is an intercept. That can hide a combination from
                // the rank check of the solver, because only rounding is left and the solver scales it to about one. So check the
                // columns as they were before. Do that first, because it can name the column.
                var solver = LeastSquares.CreateFor<double, double>(intercept ? design.Slice([0.., 1..]) : design, y, intercept,
                    checkRank: false);
                cancellation.Check();
                if (checkColumns && DesignRank.FindFirst(solver) is >= 0 and var column)
                {
                    return new RankDeficient { AliasedColumn = spec.Design.Schema.Columns[column] };
                }

                // The limit of the solver grows with the number of rows, so it also finds rounding that builds up over many rows.
                cancellation.Check();
                solver.EnsureSolvable();
                result = solver.Fit<double>(y, correct, removed, restore, isNoise, allowed);
            }
        }
        catch (InvalidOperationException)
        {
            // The solver rejects wide designs and numerically deficient QR factors.
            return new RankDeficient();
        }

        cancellation.Check();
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
}
