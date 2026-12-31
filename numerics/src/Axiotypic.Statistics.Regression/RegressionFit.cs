// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Results shared by Gaussian, binomial and Poisson fits.</summary>
/// <remarks>
/// <para>
/// The design matrix has a row for each observation and a column for each coefficient. Multiplying each
/// column by its coefficient, adding the products and including any offset gives the linear predictor.
/// For a Gaussian fit this is a mean. A binomial fit converts log odds to a probability and a Poisson fit
/// converts a log mean to an expected count.
/// </para>
/// Every fit is a <see cref="GaussianFit"/>, a <see cref="BinomialFit"/> or a <see cref="PoissonFit"/>. A C#
/// <c>switch</c> over these types needs no other arm.
/// </remarks>
public closed class RegressionFit : IContentSource // F# ignores closed, so the constructors stay private protected.
{
    private readonly RegressionSpec? _specification;

    private protected RegressionFit(RegressionSpec spec, int iterations)
        : this(new FitSummary(spec.Design.Schema, spec.Link, spec.Offset?.IsLogExposure, spec.Design.RowCount, iterations))
        => _specification = spec;

    private protected RegressionFit(FitSummary summary) => Summary = summary;

    private protected static InvalidOperationException TrainingDataRequired => FitSummary.TrainingDataRequired();

    /// <summary>Throws the named error for a fit without its rows. Call it before any check of the estimates.</summary>
    internal void RequireTrainingData() => _ = Specification;

    internal FitSummary Summary { get; }

    /// <summary>Gets whether this fit still has the rows that it was fitted to. It is false after a reload.</summary>
    /// <remarks>
    /// These need the rows: <see cref="Specification"/>, <see cref="FittedValues"/>, <see cref="Residuals"/>,
    /// <see cref="WithErrors"/>, each comparison with another fit, the score test and each method that resamples the rows.
    /// So do the Pearson residuals, deviance residuals and leverage of a <see cref="CountFit"/>. Without the rows, encode
    /// new ones with <see cref="Schema"/> to predict, or fit the original data again. <see cref="TrainingData"/> does not
    /// answer this question, because it describes the file.
    /// </remarks>
    public bool HasTrainingRows => _specification is not null;
    /// <summary>Gets the specification supplied to Fit.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasTrainingRows"/> is false.</exception>
    public RegressionSpec Specification => _specification ?? throw TrainingDataRequired;
    /// <summary>Gets the columns, category levels and transformations to reuse for new rows.</summary>
    public DesignSchema Schema => Summary.Schema;
    /// <summary>Gets the original number of observations.</summary>
    public int ObservationCount => Summary.Observations;
    /// <summary>Gets the number of reweighting iterations, zero for direct solvers.</summary>
    public int Iterations => Summary.Iterations;
    /// <summary>Gets the opt-in optimizer record. Ordinary and reloaded fits have none.</summary>
    public FitRecord? Record { get; internal set; }
    /// <summary>Gets what a saved file of this fit keeps from the training rows, which is always <see cref="SavedTrainingData.None"/>.</summary>
    /// <remarks>The estimates and the schema come from those rows. The file of a Gaussian fit can hold one training
    /// response and one value of each predictor exactly, and a category key can name a person. The value is the same
    /// before a save and after a reload. Use <see cref="HasTrainingRows"/> to check whether this fit has its rows.</remarks>
    public SavedTrainingData TrainingData { get; } = SavedTrainingData.None;

    /// <summary>Writes this fit to a stream as one complete file, and leaves the stream open.</summary>
    /// <remarks>The file has no training rows.</remarks>
    /// <param name="destination">Receives nothing if the fit cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">An input type or a comparer has no saved form, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        FitFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reduces this fit to what predictions need, so that a program can use it without this package.</summary>
    /// <remarks>
    /// The predictor takes a data frame and gives the numbers of <see cref="PredictMean"/>, bit for bit. It has its own small
    /// file. It keeps the covariance for intervals unless <see cref="PredictorOptions.IncludeCovariance"/> is false. A Gaussian
    /// fit without residual degrees of freedom has none.
    /// </remarks>
    /// <param name="options">The columns that this fit does not know, and what to keep. Null for the defaults.</param>
    /// <exception cref="ArgumentException">The options do not suit the model. Or the fit has an offset and does not know the name
    /// of its column, and <see cref="PredictorOptions.OffsetColumn"/> is null. A fit from a file never knows it.</exception>
    /// <exception cref="NotSupportedException">A predictor or a group has a type that no data frame can hold. Or the offset or the
    /// trials of the fit have a type that no file can name.</exception>
    public RegressionPredictor ToPredictor(PredictorOptions? options = null) =>
        PredictorExport.Create(this, options ?? new PredictorOptions());

    /// <summary>Describes this fit as a table of its coefficients, with their usual standard errors, tests and 95% intervals.</summary>
    /// <remarks>
    /// The notes give the number of rows, the residual degrees of freedom and the method for the errors. If the fit refuses a
    /// test, the table leaves the test out and a warning gives the reason. No number needs the training rows, so a fit
    /// from a file has the same table. For other errors, describe the result of <see cref="WithErrors"/>.
    /// </remarks>
    /// <param name="options">The culture and the number of digits. The table shows every coefficient, whatever
    /// <see cref="ContentOptions.MaxRows"/> says.</param>
    public RichContent ToContent(ContentOptions options) => FitContent.Describe(this, options);

    /// <summary>Writes the table from <see cref="ToContent"/> as text, in the invariant culture.</summary>
    public sealed override string ToString() => TextContentWriter.Render(this);

    /// <summary>Gets the estimated coefficients in schema order.</summary>
    /// <remarks>
    /// A coefficient is the change in the linear predictor for a one-unit increase in its column, holding other
    /// columns fixed. For an interaction, changing a raw predictor can change several columns together.
    /// </remarks>
    public abstract CoefficientVector Coefficients { get; }
    /// <summary>Gets the rank, the number of independent columns of the design matrix.</summary>
    public abstract int Rank { get; }
    /// <summary>Gets the number of observations less the fitted rank.</summary>
    /// <remarks>
    /// These residual degrees of freedom count the independent directions left after fitting the coefficients.
    /// A grouped binomial row counts once regardless of its number of trials.
    /// </remarks>
    public int DegreesOfFreedom => ObservationCount - Rank;
    /// <summary>Gets the estimated coefficient covariance in schema order.</summary>
    /// <remarks>
    /// Entry [i, i] is the estimated variance of coefficient i. Its square root is the standard error. Entry
    /// [i, j] describes how estimates i and j tend to vary together across samples. Use the covariance when
    /// combining estimates, even for a simple difference.
    /// </remarks>
    public abstract ReadOnlyTensorSpan<double> Covariance { get; }
    /// <summary>Gets fitted means including offsets. Binomial fits give the probability of success per trial.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasTrainingRows"/> is false.</exception>
    public abstract ReadOnlySpan<double> FittedValues { get; }
    /// <summary>Gets observed responses minus fitted means. Binomial responses are proportions.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasTrainingRows"/> is false.</exception>
    public abstract ReadOnlySpan<double> Residuals { get; }
    /// <summary>Gets the residual deviance on the unit dispersion scale.</summary>
    /// <remarks>
    /// For a Gaussian fit this is the sum of squared residuals. For count models it is twice the log likelihood
    /// lost relative to a model that fits a separate mean to each row. A smaller value indicates a closer fit
    /// to the same observations.
    /// </remarks>
    public abstract double Deviance { get; }
    /// <summary>Gets the maximized log likelihood including normalizing constants.</summary>
    public abstract double LogLikelihood { get; }
    /// <summary>Predicts the mean response for each new row on the original response scale.</summary>
    /// <param name="rows">Rows encoded with this fit's <see cref="Schema"/>, even after reloading.</param>
    /// <param name="offset">One offset per row of the same kind used in training, or null if none was used.</param>
    /// <returns>Means in row order. A missing predictor gives NaN for that row.</returns>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <exception cref="OverflowException">The predictor or mean overflows for a row with complete inputs.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var x = Series.Create([0d, 1, 2], name: "x");
    /// var y = Series.Create([1d, 4, 4], name: "y");
    /// var spec = Gaussian(y).On(Intercept + x);
    /// var fit = GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
    /// ReadOnlyDataFrame next = [ReadOnlySeries.Create([1.5], name: "x")];
    /// var rows = fit.Schema.Transform(next);
    /// double predicted = fit.PredictMean(rows)[0]; // 1.5 + 1.5 * 1.5 = 3.75
    /// </code>
    /// </example>
    public abstract double[] PredictMean(DesignMatrix rows, Offset? offset = null);

    /// <summary>Subtracts the offsets and Xb from a Gaussian response, and rounds only the result.</summary>
    /// <remarks>
    /// A model with the columns of X has the same F or likelihood ratio for this response as for the original one without its
    /// offsets, whatever b is. So the rounding of b does not matter. The residuals of a fit are not enough, because not every
    /// fit keeps the fractions of the offsets if the response is very large.
    /// </remarks>
    /// <param name="spec">The specification of a Gaussian model, which gives X.</param>
    /// <param name="coefficients">The numbers b, one for each column of X.</param>
    internal static GaussianResponse SubtractMeans(RegressionSpec spec, CoefficientVector coefficients)
    {
        var values = ((GaussianResponse)spec.Response).Values;
        var residuals = new double[values.Length];
        for (var i = 0; i < residuals.Length; i++)
        {
            residuals[i] = LeastSquares.Difference(values[i], spec.Design.RowSpan(i), coefficients.AsReadOnlySpan(), -spec.OffsetAt(i));
        }

        return Response.Gaussian(Series.Create(residuals, name: spec.Response.Name));
    }

    internal abstract double EstimateRow(ReadOnlySpan<double> weights, Span<double> factor);

    /// <summary>Estimates how far each coefficient, or each row of a contrast, is from a number near it.</summary>
    /// <remarks>
    /// A difference keeps digits that the estimate itself does not have room for. A Gaussian fit also takes out what rounding did
    /// to its coefficients.
    /// </remarks>
    /// <param name="contrast">The contrast, or null for the coefficients.</param>
    /// <param name="origins">The numbers to subtract, one for each estimate.</param>
    /// <param name="errors">Receives the most that rounding could still have changed each difference.</param>
    internal abstract double[] EstimateDifferences(Contrast? contrast, ReadOnlySpan<double> origins, Span<double> errors);

    /// <summary>Gets the standard error that an estimate would have if the only noise were the rounding of the responses.</summary>
    internal abstract double GetRoundingNoise(ReadOnlySpan<double> weights);

    /// <summary>Gets the row of one coefficient in a square root of the covariance.</summary>
    /// <returns>The power of two that multiplies the row, which keeps its entries in range.</returns>
    private protected abstract int CopyFactorRow(int index, Span<double> row);

    /// <summary>Measures the terms that <see cref="EstimateRow"/> adds to make the factor of each contrast row.</summary>
    /// <param name="contrast">At least two rows from the schema of this fit.</param>
    /// <param name="scales">Multiplies each column of the factor before the terms are measured. If there are none, the
    /// columns stay as they are.</param>
    /// <param name="sizes">Receives the sum of the lengths of the terms for each row. Rounding in the factor is relative to
    /// this sum, and not to the length of the factor.</param>
    internal abstract void MeasureTerms(Contrast contrast, ReadOnlySpan<double> scales, Span<Scaled> sizes);

    /// <summary>Gets the length of one row of a factor, with a value of at least one unless the length is zero.</summary>
    /// <param name="row">The row.</param>
    /// <param name="scales">Multiplies each element, or empty.</param>
    internal static Scaled GetLength(ReadOnlySpan<double> row, ReadOnlySpan<double> scales)
    {
        var norm = new ScaledNorm();
        for (var i = 0; i < row.Length; i++)
        {
            var element = new Scaled(row[i], 0).Normalize();
            var scale = scales.IsEmpty ? new Scaled(1, 0) : new Scaled(scales[i], 0).Normalize();
            norm.Add(new Scaled(element.Value * scale.Value, element.Exponent + scale.Exponent));
        }

        return norm.Length.Normalize();
    }

    private protected virtual void RequireInference() { }

    /// <summary>Estimates linear functions with their full covariance, excluding fixed offsets.</summary>
    /// <remarks>
    /// A contrast is a set of weights on the coefficients. For example, weights 0, 1 and −1 subtract the third
    /// coefficient from the second. Each contrast row gives one estimate on the linear predictor scale.
    /// For a difference in predicted means in a Gaussian model, add any difference in offsets separately.
    /// </remarks>
    /// <exception cref="OverflowException">An estimate is outside the range of a double.</exception>
    /// <exception cref="ArgumentException">The contrast belongs to another schema.</exception>
    /// <exception cref="InvalidOperationException">A Gaussian fit has no residual degrees of freedom, or rounding could change
    /// its tests.</exception>
    public ContrastEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        return Estimate(contrast, nameof(contrast));
    }

    private protected ContrastEstimate Estimate(Contrast contrast, string parameter)
    {
        return new ContrastEstimate(CheckContrast(contrast, parameter), this);
    }

    /// <summary>Returns a view of this fit whose standard errors, tests and intervals use another method.</summary>
    /// <remarks>
    /// <para>
    /// Use <see cref="ErrorMethod.UnequalVariance"/> for independent rows with unequal variances or
    /// <see cref="ErrorMethod.Groups(GroupIndex)"/> for independent groups of related observations.
    /// Both need more observations than fitted coefficients.
    /// </para>
    /// The estimates do not change, and neither does this fit. Every result of the view names the method. Each call
    /// reads the training rows again, so keep the view if you need several results.
    /// </remarks>
    /// <param name="method">The method. The rows that it describes must be the training rows, in the same order.</param>
    /// <exception cref="ArgumentException">The method describes another number of rows.</exception>
    /// <exception cref="InvalidOperationException">The fit was loaded from a file, which holds no training rows. Or the
    /// method cannot be used with this fit, and the message gives the reason.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var x = Series.Create([0d, 1, 2, 3, 4], name: "x");
    /// var y = Series.Create([1d, 3, 2, 6, 8], name: "y");
    /// var fit = GeneralizedLinearModel.FitGaussian(Gaussian(y).On(Intercept + x)).GetFitOrThrow();
    /// var robust = fit.WithErrors(ErrorMethod.UnequalVariance());
    /// var slope = robust.GetCoefficientTest(1);
    /// double estimate = slope.Estimate; // Still 1.7
    /// double error = slope.StandardError; // Uses the HC3 correction
    /// </code>
    /// </example>
    public RobustInference WithErrors(ErrorMethod method)
    {
        ArgumentNullException.ThrowIfNull(method);
        RequireTrainingData();
        if (method.RowCount is int rows && rows != ObservationCount)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The method describes {rows} rows, and the fit has {ObservationCount}."), nameof(method));
        }

        return new RobustInference(this, method);
    }

    /// <summary>Writes what the robust methods need of each training row.</summary>
    /// <param name="rows">Receives a vector u for each observation.</param>
    /// <param name="scores">Receives the residuals, each in the units that its vector needs.</param>
    /// <param name="sizes">Receives the size of the numbers that each score is the difference of.</param>
    /// <param name="leverage">Receives the pull of each observation on its own fitted value.</param>
    /// <remarks>
    /// Let f be the factor that <see cref="EstimateRow"/> writes for a linear function. An observation adds f·u times its
    /// score to the error of the estimate, to first order.
    /// </remarks>
    private protected abstract void ReadScores(Span<double> rows, Span<double> scores, Span<double> sizes,
        Span<double> leverage);

    internal void GetScores(Span<double> rows, Span<double> scores, Span<double> sizes, Span<double> leverage)
    {
        RequireInference();
        ReadScores(rows, scores, sizes, leverage);
    }

    /// <summary>Returns the contrast if this fit can evaluate it.</summary>
    /// <param name="contrast">The contrast.</param>
    /// <param name="parameter">The parameter through which the caller of the public member gave it.</param>
    internal Contrast CheckContrast(Contrast contrast, string parameter)
    {
        RequireInference();
        if (contrast.Schema != Schema)
        {
            throw new ArgumentException("Use a contrast from the fitted schema.", parameter);
        }

        return contrast;
    }

    /// <summary>Tests independent linear restrictions with an F or chi-squared reference distribution.</summary>
    /// <remarks>
    /// A restriction sets a weighted sum of coefficients equal to a target. The Wald test compares all these
    /// differences from their targets with their joint uncertainty. The null hypothesis is that all restrictions
    /// hold. A Gaussian fit uses an F reference distribution. Binomial and Poisson fits use a large-sample
    /// chi-squared approximation. Independent here means that no row is a linear combination of the others.
    /// </remarks>
    /// <exception cref="ArgumentException">The hypothesis belongs to another schema, or its rows are dependent. Independent
    /// rows are also refused if rounding hides that they are. To avoid that, subtract an origin from a predictor that is far
    /// from zero, such as a year.</exception>
    /// <exception cref="InvalidOperationException">A Gaussian fit has no residual variance, or rounding could change its
    /// tests.</exception>
    public abstract WaldTestResult WaldTest(LinearHypothesis hypothesis);

    private protected double WaldStatistic(LinearHypothesis hypothesis)
    {
        CheckContrast(hypothesis.Contrast, nameof(hypothesis));
        if (hypothesis.Contrast.RowCount > Rank)
        {
            throw new ArgumentException("There are more restrictions than independent columns in the design.", nameof(hypothesis));
        }

        // The terms of a row can be far larger than its standard error, for example if a predictor is a year, and the
        // rounding is relative to the terms. In units of its terms, one limit holds for every row. A separate limit for each
        // row would not work, because a row with little rounding can depend on rows with much more.
        var count = hypothesis.Contrast.RowCount;
        Scaled[] sizes = [];
        if (count > 1)
        {
            sizes = new Scaled[count];
            MeasureTerms(hypothesis.Contrast, [], sizes);
        }

        return WaldStatistic(hypothesis, Rank, EstimateRow, sizes);
    }

    /// <summary>Estimates a linear function and writes a vector whose length is its standard error.</summary>
    internal delegate double RowEstimator(ReadOnlySpan<double> weights, Span<double> factor);

    /// <summary>Gets the Wald sum of squares for a covariance B Bᵀ, whose rows L B have only the rounding of their terms.</summary>
    /// <param name="hypothesis">The restrictions, no more of them than the width.</param>
    /// <param name="width">The number of columns of B, which is the number of coefficients.</param>
    /// <param name="estimate">Gives each estimate and its row of L B.</param>
    /// <param name="sizes">The size of the terms of each row, from <see cref="MeasureTerms"/>.</param>
    /// <exception cref="ArgumentException">The rows of L B are dependent, or a standard error is zero or not finite.</exception>
    internal static double WaldStatistic(LinearHypothesis hypothesis, int width, RowEstimator estimate,
        ReadOnlySpan<Scaled> sizes) =>
        WaldStatistic(KeepInRange(hypothesis, sizes), width, estimate,
            GetRoundingLimit(hypothesis.Contrast.RowCount, width)) ?? throw DependentRows(nameof(hypothesis));

    internal static ArgumentException DependentRows(string parameter) =>
        new("The joint test requires independent contrast rows. If these rows are independent, rounding hides that they " +
            "are. " + OriginAdvice, parameter);

    /// <summary>What to do when the terms of a contrast row are far larger than its standard error.</summary>
    internal const string OriginAdvice = RegressionRounding.OriginAdvice;

    /// <summary>What a Gaussian fit says if its movement is more than <see cref="LargestMovement"/>.</summary>
    internal const string LostDigits = RegressionRounding.LostDigits;

    /// <summary>What to do if large terms cancel because two predictors are nearly the same.</summary>
    internal const string RepeatAdvice = RegressionRounding.RepeatAdvice;

    /// <summary>How far rounding in the coefficients may move the fitted values before the tests are refused.</summary>
    /// <remarks>
    /// The unit is the residual standard deviation. An estimate then moves by at most this many of its standard errors.
    /// </remarks>
    internal const double LargestMovement = RegressionRounding.Largest;

    /// <summary>The largest relative error of rounding to a double, 2⁻⁵³.</summary>
    internal const double UnitRoundoff = RegressionRounding.UnitRoundoff;

    /// <summary>Gets how large the smallest singular value of dependent rows of L B can be, in units of their terms.</summary>
    internal static double GetRoundingLimit(int count, int width) => count * width * DoubleConstants.MachineEpsilon;

    /// <summary>Restrictions whose terms are far above the smallest double.</summary>
    /// <param name="Contrast">The rows.</param>
    /// <param name="Targets">The target of each row.</param>
    /// <param name="Sizes">The size of each row, no smaller than its standard error. If there are none, the standard errors
    /// are the sizes.</param>
    internal sealed record Restrictions(Contrast Contrast, Scaled[] Targets, Scaled[] Sizes);

    /// <summary>Multiplies each row that has only very small terms, and its target, by a power of two.</summary>
    /// <param name="hypothesis">The restrictions.</param>
    /// <param name="sizes">The size of the terms of each row, or none to leave every row as it is.</param>
    /// <remarks>
    /// Near the smallest double, rounding is no longer relative to the terms. Rows that depend on each other then look
    /// independent.
    /// </remarks>
    internal static Restrictions KeepInRange(LinearHypothesis hypothesis, ReadOnlySpan<Scaled> sizes)
    {
        // The smallest double with all its digits is 2^-1022. From this limit up, no term that matters loses digits.
        const int Smallest = -900;
        var contrast = hypothesis.Contrast;
        var targets = new Scaled[contrast.RowCount];
        var scaled = sizes.ToArray();
        Contrast[]? rows = null;
        for (var i = 0; i < targets.Length; i++)
        {
            targets[i] = new Scaled(hypothesis.Target[i], 0);
            if (sizes.IsEmpty || sizes[i].Normalize().Exponent >= Smallest)
            {
                continue;
            }

            // The standard errors can be so small that the weights would become too large for a double.
            var weights = contrast.RowSpan(i).ToArray();
            var shift = Math.Max(sizes[i].Normalize().Exponent, Math.ILogB(TensorPrimitives.MaxMagnitude<double>(weights)) - 1000);
            for (var j = 0; j < weights.Length; j++)
            {
                weights[j] = Math.ScaleB(weights[j], -shift);
            }

            rows ??= [.. Enumerable.Range(0, targets.Length).Select(row =>
                Contrast.Linear(contrast.Schema, contrast.RowSpan(row), contrast.Labels[row]))];
            rows[i] = Contrast.Linear(contrast.Schema, weights, contrast.Labels[i]);
            targets[i] = new Scaled(hypothesis.Target[i], -shift);
            scaled[i] = new Scaled(sizes[i].Value, sizes[i].Exponent - shift);
        }

        return new Restrictions(rows is null ? contrast : Contrast.Stack(rows), targets, scaled);
    }

    /// <summary>Gets the Wald sum of squares for a covariance B Bᵀ, whose rows L B the estimator writes.</summary>
    /// <param name="hypothesis">The restrictions, no more of them than the width.</param>
    /// <param name="width">The number of columns of B.</param>
    /// <param name="estimate">Gives each estimate and its row of L B.</param>
    /// <param name="tolerance">The rows are dependent if the smallest singular value of L B is no larger than this, after
    /// each row is divided by its size.</param>
    /// <returns>The statistic, or null if the rows of L B are dependent.</returns>
    internal static double? WaldStatistic(Restrictions hypothesis, int width, RowEstimator estimate, double tolerance)
    {
        // Let B Bᵀ = V. Divide each row of L B and the corresponding difference by the size of the row. QR on the transpose
        // checks rank without forming L V Lᵀ.
        var (contrast, targets, sizes) = hypothesis;
        var count = contrast.RowCount;
        var factors = new double[checked(count * width)];
        var difference = new double[count];
        for (var i = 0; i < count; i++)
        {
            var row = factors.AsSpan(i * width, width);
            var value = estimate(contrast.RowSpan(i), row);
            var error = 0.0;
            foreach (var element in row)
            {
                error = double.Hypot(error, element);
            }

            if (!(error > 0) || !double.IsFinite(error))
            {
                throw new ArgumentException("Each restriction needs a finite, positive standard error.", nameof(hypothesis));
            }

            // The size and the distance can leave the range of a double when the standard error and the estimate do not, so
            // keep their powers of two apart.
            var size = (sizes.Length == 0 ? new Scaled(error, 0) : sizes[i]).Normalize();
            difference[i] = new Scaled(value, 0).Subtract(targets[i]).Ratio(size);
            foreach (ref var element in row)
            {
                element = Math.ScaleB(element, -size.Exponent) / size.Value;
            }
        }

        if (count == 1)
        {
            return difference[0] * difference[0];
        }

        var transpose = new ReadOnlyTensorSpan<double>(factors, [width, count], [1, width]);
        var qr = QrFactorization.Create(transpose, pivotColumns: true);
        var r = qr.CopyR();
        // A triangle can be nearly singular although each of its diagonals is large, so they do not show the rank.
        if (SvdFactorization.ComputeSingularValues(new ReadOnlyTensorSpan<double>(r, [count, count]))[^1] <= tolerance)
        {
            return null;
        }

        // (L B)ᵀ P = Q R. Solve Rᵀ z = Pᵀ difference. The Wald sum of squares is zᵀ z.
        var z = new double[count];
        for (var i = 0; i < count; i++)
        {
            var rhs = difference[qr.ColumnPermutation[i]];
            for (var j = 0; j < i; j++)
            {
                rhs = Math.FusedMultiplyAdd(-r[j * count + i], z[j], rhs);
            }

            z[i] = rhs / r[i * count + i];
        }

        return PinnedPrimitives.Dot<double>(z, z);
    }

    /// <summary>Checks that the covariance is F Fᵀ for the factor F that the tests and intervals use.</summary>
    internal bool CovarianceMatchesFactor()
    {
        var p = Rank;
        var covariance = new double[checked(p * p)];
        Covariance.FlattenTo(covariance);
        var factor = new double[covariance.Length];
        var exponents = new int[p];
        for (var i = 0; i < p; i++)
        {
            exponents[i] = CopyFactorRow(i, factor.AsSpan(i * p, p));
        }

        return CovarianceMatchesFactor(covariance, factor, exponents);
    }

    /// <summary>Checks that a covariance is F Fᵀ, where row i of F is a saved row times two to the power of exponent i.</summary>
    /// <remarks>
    /// Rounding differs between the two, so this allows a small part of the product of two standard errors. A variance is a
    /// sum of squares, so no rounding can make it negative. This overwrites the factor and the exponents.
    /// </remarks>
    internal static bool CovarianceMatchesFactor(ReadOnlySpan<double> covariance, double[] factor, int[] exponents)
    {
        const double Tolerance = 1e-9;
        var p = exponents.Length;

        // Give each row a power of two of its own, so that no product of two rows leaves the range of a double.
        var norms = new double[p];
        for (var i = 0; i < p; i++)
        {
            var row = factor.AsSpan(i * p, p);
            var largest = Math.Abs(TensorPrimitives.MaxMagnitude<double>(row));
            if (largest != 0)
            {
                var shift = Math.ILogB(largest);
                exponents[i] += shift;
                foreach (ref var value in row)
                {
                    value = Math.ScaleB(value, -shift);
                }
            }

            if (covariance[i * p + i] < 0)
            {
                return false;
            }

            norms[i] = Math.Sqrt(PinnedPrimitives.Dot<double>(row, row));
            for (var j = 0; j <= i; j++)
            {
                var other = factor.AsSpan(j * p, p);
                if (!Matches(covariance[i * p + j], row, other, exponents[i] + exponents[j], Tolerance * norms[i] * norms[j]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Compares an entry with the product of two scaled rows times a power of two.</summary>
    private static bool Matches(double saved, ReadOnlySpan<double> row, ReadOnlySpan<double> other, int exponent, double tolerance)
    {
        if (!double.IsFinite(saved))
        {
            // Only a variance that a double cannot hold is infinite. A sum for two coefficients can also leave the
            // range on the way to a result within it, and then it can be infinite or not a number.
            var sums = Vector<double>.Zero;
            var k = 0;
            for (; k <= row.Length - Vector<double>.Count; k += Vector<double>.Count)
            {
                sums += Vector.Abs(new Vector<double>(row[k..]) * new Vector<double>(other[k..]));
            }

            var magnitude = Vector.Sum(sums);
            for (; k < row.Length; k++)
            {
                magnitude += Math.Abs(row[k] * other[k]);
            }

            return (row != other || double.IsPositiveInfinity(saved)) &&
                double.IsInfinity(Math.ScaleB(magnitude + tolerance, exponent));
        }

        // Compare a large entry in smaller units. Below the normal range each term has only an absolute precision.
        var product = PinnedPrimitives.Dot(row, other);
        var units = Math.Max(exponent, 0);
        var slack = Math.ScaleB(row.Length * double.Epsilon, -units);
        return Math.Abs(Math.ScaleB(saved, -units) - Math.ScaleB(product, exponent - units)) <=
            Math.ScaleB(tolerance, exponent - units) + slack;
    }

    internal int CheckNested(RegressionFit reduced)
    {
        return CheckNested(reduced, Specification, Rank);
    }

    internal static int CheckNested(RegressionFit reduced, RegressionSpec full, int rank)
    {
        GeneralizedLinearModel.RequireFixedEffects(full);
        return CheckPopulationColumns(reduced.Specification, full, rank);
    }

    internal static int CheckPopulationColumns(RegressionSpec reduced, RegressionSpec full, int rank)
    {
        var omitted = rank - reduced.Design.ColumnCount;
        if (omitted <= 0 || !ReferenceEquals(reduced.Response, full.Response) ||
            !ReferenceEquals(reduced.Offset, full.Offset))
        {
            throw new ArgumentException("Supply a smaller fit using the same response and offsets.", nameof(reduced));
        }

        return CheckNestedColumns(reduced, full, rank);
    }

    /// <summary>Checks that one design has some of the columns of another, and gets how many it lacks.</summary>
    internal static int CheckNestedColumns(RegressionSpec reduced, RegressionSpec full, int rank)
    {
        var omitted = rank - reduced.Design.ColumnCount;
        if (omitted <= 0 || reduced.Design.RowCount != full.Design.RowCount)
        {
            throw new ArgumentException("Supply a smaller fit to the same rows.", nameof(reduced));
        }

        var k = 0;
        for (var j = 0; j < reduced.Design.ColumnCount; j++)
        {
            while (k < rank && full.FullColumnIndices[k] != reduced.FullColumnIndices[j])
            {
                k++;
            }

            if (k == rank)
            {
                throw new ArgumentException("The retained columns must be nested.", nameof(reduced));
            }

            for (var i = 0; i < reduced.Design.RowCount; i++)
            {
                if (reduced.Design[i, j] != full.Design[i, k])
                {
                    throw new ArgumentException("The encoded columns or their row order differ.", nameof(reduced));
                }
            }

            k++;
        }

        return omitted;
    }
}
