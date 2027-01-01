// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Content;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// The factor is a matrix B for which B Bᵀ is the covariance.
internal sealed record MixedEstimates(CoefficientVector Beta, ReadOnlyMemory<double> Covariance,
    ReadOnlyMemory<double> CovarianceFactor, double Dispersion, double LogLikelihood,
    IReadOnlyList<FittedGroupEffects> Varying, MixedModelFactorization Factorization, MixedCovarianceMethod CovarianceMethod);

// The population part of the means of the training rows, in two parts. Row i has the mean Known[i] + x_i'Rest. A fit with very
// large offsets needs this, because one coefficient would lose the digits that the offsets do not cancel.
internal sealed record PopulationMeans(double[] Known, double[] Rest);

/// <summary>Population estimates and conditional modes from a mixed-effects fit.</summary>
/// <remarks>
/// The population coefficients describe the shared part of the linear predictor. Each varying block
/// adds a deviation for the row's group. For a random intercept, for example, all pupils in one school
/// share an adjustment to the population intercept.
/// </remarks>
/// <example>
/// In F#, give the school identifiers a set of categories. Their numbers label groups.
/// The first school's average is 1. Its fitted mean is closer to the shared mean of 4 because
/// the schools provide information about each other.
/// <code language="fsharp">
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Regression
/// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
///
/// let scores = Series.Create([| 0.; 1.; 2.; 2.; 3.; 4.; 4.; 5.; 6.; 6.; 7.; 8. |], name = "score")
/// let ids = Array.init 12 (fun i -&gt; 1 + i / 3)
/// let levels = CategorySet&lt;int&gt;([| 1; 2; 3; 4 |])
/// let school = Series.Create(ids, name = "school", categories = levels)
/// let spec = Gaussian(scores).On(Intercept + Varying(Intercept, school))
/// let fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow()
/// let shared = fit.Coefficients[0]     // 4
/// let first = fit.FittedValues[0]      // About 1.15
/// let test = fit.GetCoefficientTest 0 // About 3 degrees of freedom for four schools
/// </code>
/// </example>
public sealed partial class MixedModelFit : IContentSource
{
    // A loaded fit has none of these. The arrays have one entry for each training row.
    private readonly RegressionSpec? _specification;
    private readonly double[]? _factors;
    private readonly double[]? _fitted;
    private readonly double[]? _residuals;
    private readonly ModelSchema? _modelSchema;
    private StrongBox<bool?[]?>? _overestimated;

    internal MixedModelFit(RegressionSpec spec, MixedModelMethod method, int order, int iterations, double gradient,
        MixedEstimates estimates, double[] factors, PopulationMeans? means = null)
    {
        _specification = spec;
        _factors = factors;
        Summary = new FitSummary(spec.Design.Schema, spec.Link, spec.Offset?.IsLogExposure, spec.Design.RowCount, iterations);
        Method = method;
        QuadratureOrder = order;
        ProjectedGradientNorm = gradient;
        Estimates = estimates;
        if (spec.Response is GaussianResponse)
        {
            _satterthwaite = new(() => SatterthwaiteInference.Evaluate(this));
        }

        if (method == MixedModelMethod.RestrictedMaximumLikelihood)
        {
            _kenwardRoger = new(() => KenwardRogerInference.Evaluate(this));
        }

        var training = Varying.Select(e => e.ForRows(e.Block.Design, e.Block.Groups)).ToArray();
        _fitted = means is null
            ? Predict(spec.Design, training, spec.Offset is { } offset ? offset.Values : default, Coefficients.AsReadOnlySpan())
            : Predict(spec.Design, training, means.Known, means.Rest);
        _residuals = new double[ObservationCount];
        for (var i = 0; i < ObservationCount; i++)
        {
            var observed = spec.Response switch
            {
                GaussianResponse g => g.Values[i],
                BinomialResponse b => (double)b.Successes[i] / b.Trials[i],
                PoissonResponse p => p.Counts[i],
            };
            _residuals[i] = observed - _fitted[i];
        }
    }

    internal MixedModelFit(FitSummary summary, ModelSchema schema, MixedModelMethod method, int order, double gradient,
        MixedEstimates estimates, SmallSampleOutcome<SatterthwaiteSummary>? satterthwaite,
        SmallSampleOutcome<KenwardRogerSummary>? kenwardRoger)
    {
        Summary = summary;
        _modelSchema = schema;
        Method = method;
        QuadratureOrder = order;
        ProjectedGradientNorm = gradient;
        Estimates = estimates;
        _satterthwaite = satterthwaite is null ? null : new(satterthwaite);
        if (method == MixedModelMethod.RestrictedMaximumLikelihood)
        {
            _kenwardRoger = kenwardRoger is not null ? new(kenwardRoger) : new(() => throw FitSummary.TrainingDataRequired(
                "To use the Kenward-Roger adjustment after a reload, save the fit with includeKenwardRoger."));
        }
    }

    internal FitSummary Summary { get; private set; }
    internal ModelSchema ModelSchema => _modelSchema ?? ModelSchema.From(Specification);
    internal ReadOnlySpan<double> Factors => _factors ?? throw FitSummary.TrainingDataRequired();
    internal ReadOnlyMemory<double> CovarianceMemory => Estimates.Covariance;
    internal ReadOnlyMemory<double> CovarianceFactor => Estimates.CovarianceFactor;
    internal CoefficientFactor CoefficientFactor => new(Coefficients, CovarianceFactor);
    private MixedEstimates Estimates { get; }

    /// <summary>Gets whether this fit still has the rows that it was fitted to. It is false after a reload.</summary>
    /// <remarks>
    /// These need the rows: <see cref="Specification"/>, <see cref="FittedValues"/>, <see cref="Residuals"/>,
    /// <see cref="FittedGroupEffects.Block"/> and <see cref="ParametricBootstrapTest"/>. So does <see cref="KenwardRoger"/>,
    /// unless the file was saved with it, and <see cref="IsSeparated"/> for a binomial fit. Without the rows, encode new ones
    /// with <see cref="Schema"/> to predict, or fit the original data again. <see cref="TrainingData"/> does not answer this
    /// question, because it describes the file.
    /// </remarks>
    public bool HasTrainingRows => _specification is not null;
    /// <summary>Gets the fitted specification, including the original group lookups.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasTrainingRows"/> is false.</exception>
    public RegressionSpec Specification => _specification ?? throw FitSummary.TrainingDataRequired();
    /// <summary>Gets the fitted population encoding.</summary>
    public DesignSchema Schema => Summary.Schema;
    /// <summary>Gets the estimation method after resolving the family default.</summary>
    public MixedModelMethod Method { get; }
    /// <summary>Gets the number of quadrature nodes for each group. It is one for Laplace, and zero for a Gaussian fit,
    /// which needs no quadrature.</summary>
    public int QuadratureOrder { get; }
    /// <summary>Gets the factorization used after resolving automatic selection.</summary>
    public MixedModelFactorization Factorization => Estimates.Factorization;
    /// <summary>Gets the number of training rows.</summary>
    public int ObservationCount => Summary.Observations;
    /// <summary>Gets the number of accepted outer optimization steps.</summary>
    /// <remarks>When the solver makes several attempts, only the steps of the selected attempt count. A second
    /// search for precision with large Gaussian offsets adds its steps to the first search's count.</remarks>
    public int Iterations => Summary.Iterations;
    /// <summary>Gets the opt-in optimizer record. Ordinary and reloaded fits have none.</summary>
    public FitRecord? Record { get; internal set; }
    /// <summary>Gets the projected gradient infinity norm in predictor-scaled coordinates.</summary>
    /// <remarks>
    /// This is the largest absolute slope of the objective after scaling and allowing for parameter bounds.
    /// A small value means the solver found little local improvement in any allowed direction.
    /// </remarks>
    public double ProjectedGradientNorm { get; }
    /// <summary>Gets the fitted population coefficients in schema order.</summary>
    public CoefficientVector Coefficients => Estimates.Beta;
    /// <summary>Gets the population design rank.</summary>
    public int Rank => Coefficients.Length;
    /// <summary>Gets the covariance of the population coefficients, from the formula that <see cref="CovarianceMethod"/> gives.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(Estimates.Covariance.Span, [Rank, Rank]);
    /// <summary>Gets the formula of <see cref="Covariance"/>.</summary>
    /// <remarks>
    /// This is <see cref="MixedCovarianceMethod.Curvature"/> for counts, with three exceptions. The caller can ask for
    /// <see cref="MixedCovarianceMethod.KnownVariances"/>. The second derivatives can fail to give a covariance matrix.
    /// A fit from a file of version 3 or earlier of the format keeps the covariance that it was saved with.
    /// </remarks>
    public MixedCovarianceMethod CovarianceMethod => Estimates.CovarianceMethod;
    /// <summary>Gets the estimated Gaussian residual variance, or one for counts.</summary>
    /// <remarks>
    /// For a Gaussian model this measures variation left within groups after accounting for the fitted effects.
    /// For counts the response family already determines how variance depends on the mean.
    /// </remarks>
    public double Dispersion => Estimates.Dispersion;
    /// <summary>Gets the normalized marginal log likelihood, restricted for REML and approximate for counts.</summary>
    public double LogLikelihood => Estimates.LogLikelihood;
    /// <summary>Gets fitted effects in specification order.</summary>
    public IReadOnlyList<FittedGroupEffects> Varying => Estimates.Varying;
    /// <summary>Whether any estimated group covariance is near a rank boundary.</summary>
    /// <remarks>
    /// A near-zero group variance or nearly perfect correlation can leave fewer independent sources of
    /// variation than the model allows. Such a fit can converge. The Satterthwaite tests are unavailable.
    /// </remarks>
    public bool IsSingular => Varying.Any(x => x.IsSingular);
    /// <summary>Whether the coefficients and the group deviations together separate the yes answers from the no answers.</summary>
    /// <remarks>
    /// <para>
    /// This is true for a binomial fit if each row has only successes or only failures, and its fitted probability is above one
    /// half for successes and below it for failures. An offset does not count for this. Larger coefficients and deviations
    /// then fit the rows even better. So the likelihood stays above a positive value however large the group variances become,
    /// and the data may set no upper limit on them. The coefficients grow with the standard deviations. Do not rely on the
    /// size of either.
    /// </para>
    /// <para>
    /// If this is false, the data can still leave the variances without a limit. For example, one yes or no answer from each
    /// group says little about how much the groups vary. If the coefficients separate the answers without the groups, the
    /// result is <see cref="Separated"/> in place of a fit.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The fit is binomial and <see cref="HasTrainingRows"/> is false.</exception>
    public bool IsSeparated
    {
        get
        {
            if (Summary.Link != Link.Logit)
            {
                return false;
            }

            var response = (BinomialResponse)Specification.Response;
            var means = Specification.Offset is null ? FittedValues
                : Predict(Specification.Design, [.. Varying.Select(e => e.ForRows(e.Block.Design, e.Block.Groups))], [], Coefficients.AsReadOnlySpan());
            for (var i = 0; i < means.Length; i++)
            {
                // A row whose probability is one half is on neither side.
                if (means[i] > 0.5 ? response.Successes[i] != response.Trials[i] : means[i] == 0.5 || response.Successes[i] != 0)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Whether the Laplace approximation probably made a standard deviation of the groups too large, or null if this fit
    /// cannot tell.</summary>
    /// <remarks>
    /// <para>
    /// This compares two likelihoods, from a more accurate calculation than that of the fit. One is for the estimated standard
    /// deviation, and one is for a value 1.25 times smaller. Each has the coefficients that are best for it. This is true if the
    /// smaller value is more likely. If the calculation needs too much work at the estimate, this compares two smaller values, and is
    /// true if the smaller of them is more likely. The coefficients can be wrong too, in either direction. If each row has one
    /// deviation, <see cref="MixedModelMethod.AdaptiveQuadrature"/> with enough nodes gives better estimates of both.
    /// </para>
    /// <para>
    /// A model with two deviations in each row has an intercept and a slope that vary, or two groupings. This then tests each
    /// standard deviation in turn, with the best size of the other one. If the two groupings cross, the calculation still
    /// approximates the integral over the grouping with fewer groups. It then does the comparison in two ways, and gives an answer
    /// only if they agree. So it often has none when the groupings have few groups.
    /// </para>
    /// <para>
    /// This is null for a Laplace fit in three cases: it has more than two deviations in each row, <see cref="HasTrainingRows"/> is
    /// false, or the calculation gives no clear answer. It is false for a Gaussian fit and for a fit with several quadrature
    /// nodes, because they do not use the approximation. The first use can take several times as long as the fit did.
    /// </para>
    /// </remarks>
    public bool? IsVariationOverestimated => QuadratureOrder != 1 ? false
        : OverestimatedDeviations is not { } found ? null
        : found.Contains(true) ? true
        : found.Contains(null) ? null : false;

    /// <summary>Whether each standard deviation of a Laplace fit is too large, in the order of the blocks and their columns.</summary>
    internal bool?[]? OverestimatedDeviations => HasTrainingRows
        ? LazyInitializer.EnsureInitialized(ref _overestimated, () => new(LaplaceCheck.PreferSmallerDeviations(this))).Value : null;

    /// <summary>The number of group deviations in each row. Adaptive quadrature needs one, and the check of a Laplace fit needs one or
    /// two.</summary>
    internal int DeviationCount => Varying.Sum(block => block.Schema.ColumnCount);

    /// <summary>Whether rounding could change a t statistic of the population coefficients by more than about 0.01.</summary>
    /// <remarks>
    /// Rounding in a coefficient β_j moves the fitted values by a small part of the terms X_j β_j. In units of the residual
    /// standard deviation, the length of that movement limits the change in any t statistic. The solver leaves errors of
    /// about the same size in the residuals. Both matter for a steep trend whose predictor is far from zero.
    /// </remarks>
    internal bool LosesDigits() => !(GetTermLength() * RegressionFit.UnitRoundoff <= RegressionFit.LargestMovement);

    /// <summary>Whether a Gaussian response that is made from the population means and the offsets could lose too many of their digits.</summary>
    /// <remarks>
    /// <see cref="GaussianFit.LosesMeans"/> has the reason. A mean here is a plain sum, so it has more roundings than one of
    /// that fit. If the means are this large, the solver can also leave too much rounding in the likelihood ratio.
    /// </remarks>
    internal bool LosesMeans()
    {
        var offsets = 0.0;
        for (var i = 0; Specification.Offset is not null && i < ObservationCount; i++)
        {
            offsets = double.Hypot(offsets, Specification.OffsetAt(i) / Math.Sqrt(Dispersion));
        }

        // Each term has one rounding, in its product or its sum. Three more come from the group effects, the offset and the
        // response less the offset.
        var length = (Rank + 3) * GetTermLength() + offsets;
        return !(length * RegressionFit.UnitRoundoff <= RegressionFit.LargestMovement);
    }

    // Adds up the lengths of the terms X_j β_j, in residual standard deviations.
    private double GetTermLength()
    {
        var design = Specification.Design;
        var terms = 0.0;
        for (var j = 0; j < Rank; j++)
        {
            var scale = Coefficients[j] / Math.Sqrt(Dispersion);
            var squares = 0.0;
            for (var i = 0; i < design.RowCount; i++)
            {
                var term = design[i, j] * scale;
                squares += term * term;
            }

            terms += Math.Sqrt(squares);
        }

        return terms;
    }

    /// <summary>Gets conditional fitted means, probabilities per trial for binomial data.</summary>
    /// <remarks>
    /// A Gaussian fit with very large offsets calculates these with more digits than <see cref="Coefficients"/> has. They can
    /// then be more precise than the means that <see cref="PredictMean"/> gives for the same rows.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="HasTrainingRows"/> is false.</exception>
    public ReadOnlySpan<double> FittedValues => _fitted ?? throw FitSummary.TrainingDataRequired();
    /// <summary>Gets observed responses minus conditional fitted means. Binomial responses are proportions.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasTrainingRows"/> is false.</exception>
    public ReadOnlySpan<double> Residuals => _residuals ?? throw FitSummary.TrainingDataRequired();
    /// <summary>Gets what a saved file of this fit keeps from the training rows.</summary>
    /// <remarks>
    /// This is <see cref="SavedTrainingData.Derived"/> for a Gaussian fit, whose file has matrices for small-sample tests,
    /// and <see cref="SavedTrainingData.None"/> for counts. Neither means that the rows are private. A group mode describes
    /// one group, and a group key can name a person. For a Poisson model with one varying intercept, the file alone gives
    /// the total of the responses in each group, which is the response itself if the group has one row. It also does for a
    /// binomial or Gaussian model with one varying intercept and no predictors. If each group of another count fit has only
    /// one row, the file and the other inputs (predictors, offsets and trial counts) can reveal every response. The value is
    /// the same before a save and after a reload. Use <see cref="HasTrainingRows"/> to check whether this fit has its rows.
    /// </remarks>
    public SavedTrainingData TrainingData => QuadratureOrder == 0 ? SavedTrainingData.Derived : SavedTrainingData.None;

    /// <summary>Writes this fit to a stream as one complete file, and leaves the stream open.</summary>
    /// <remarks>
    /// The file has no training rows. For a Gaussian fit this first prepares the small-sample tests, as the first call
    /// to <see cref="GetCoefficientTest"/> does.
    /// </remarks>
    /// <param name="destination">Receives nothing if the fit cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <param name="includeKenwardRoger">
    /// Whether <see cref="KenwardRoger"/> works after a reload. Its preparation needs memory that grows with the square
    /// of the number of group effects, so it is left out by default. It cannot work for more than 46,340 of them.
    /// </param>
    /// <exception cref="ArgumentException">The adjustment is requested for a fit that is not Gaussian REML.</exception>
    /// <exception cref="NotSupportedException">An input type or a comparer has no saved form, the file exceeds a limit, or
    /// there are too many group effects for the adjustment. The message starts with <c>InvalidValue</c> if a number in the
    /// file would not be finite, as when the squares of a predictor overflow.</exception>
    /// <exception cref="InvalidOperationException">The fit was loaded from a file without the requested adjustment.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null, bool includeKenwardRoger = false) =>
        MixedFitFormat.Save(destination, this, includeKenwardRoger, limits ?? SavedFileLimits.Default);

    /// <summary>Reduces this fit to what predictions for its groups need, so that a program can use it without this package.</summary>
    /// <remarks>
    /// The predictor takes a data frame and gives the numbers of <see cref="PredictMean"/>, bit for bit. It has its own small
    /// file. It has no covariance, because that of the coefficients does not cover the uncertainty of the group effects. The
    /// file says that it has no training data, and has the group keys and effects. If a group had one row, its effect describes
    /// that row.
    /// </remarks>
    /// <param name="options">The columns that this fit does not know, and what to keep. Null for the defaults.</param>
    /// <exception cref="ArgumentException">The options do not suit the model. Or the fit has an offset and does not know the name
    /// of its column, and <see cref="PredictorOptions.OffsetColumn"/> is null. A fit from a file never knows it.</exception>
    /// <exception cref="NotSupportedException">A predictor or a group has a type that no data frame can hold. Or the offset or the
    /// trials of the fit have a type that no file can name.</exception>
    public RegressionPredictor ToPredictor(PredictorOptions? options = null) =>
        PredictorExport.Create(this, options ?? new PredictorOptions());

    /// <summary>Describes this fit as a table of the population coefficients and one of the standard deviations of the groups.</summary>
    /// <remarks>
    /// <para>
    /// The tests and 95% intervals of a Gaussian fit are those of <see cref="GetCoefficientTest"/>, which uses Satterthwaite's
    /// method. The first call prepares them, which can take time for a large fit. A fit of counts has no tests or intervals,
    /// so its table has only the estimates and their standard errors.
    /// </para>
    /// <para>
    /// A warning says if the fit is singular, if it <see cref="IsSeparated">separates</see> the answers, if the
    /// Laplace approximation probably overestimated how much the groups vary, or why a Gaussian fit has
    /// no tests. No number needs the training rows, so a fit from a file has the same tables. A binomial fit from a file has no
    /// warning about separation, and a Laplace fit from a file has none about an <see cref="IsVariationOverestimated">
    /// overestimated</see> variation. Notes say so.
    /// </para>
    /// </remarks>
    /// <param name="options">The culture and the number of digits. The tables show every coefficient and group term, whatever
    /// <see cref="ContentOptions.MaxRows"/> says.</param>
    public RichContent ToContent(ContentOptions options) => FitContent.Describe(this, options);

    /// <summary>Writes the tables from <see cref="ToContent"/> as text, in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Predicts the mean response with all group deviations set to zero.</summary>
    /// <remarks>
    /// For a Gaussian response this also gives the mean over new groups. With a log or logit link, applying
    /// the inverse link at zero deviation generally differs from averaging over possible group deviations.
    /// </remarks>
    /// <param name="rows">Population predictors transformed with <see cref="Schema"/>.</param>
    /// <param name="offset">An offset of the training kind per row, or null if the model has none.</param>
    /// <returns>One mean per row, expressed as a probability per trial for binomial data.</returns>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <exception cref="InvalidOperationException">In a Gaussian model with offsets, the population terms almost cancel with
    /// the offset or each other, leaving too few digits for the mean.</exception>
    /// <exception cref="OverflowException">The predictor or mean overflows for a row with complete inputs.</exception>
    public double[] PredictPopulationMean(DesignMatrix rows, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        RegressionSpec.ValidateRows(Schema, Summary.IsLogExposure, rows, offset);
        return Predict(rows, [], offset is null ? default : offset.Values, Coefficients.AsReadOnlySpan(), ResidualScale);
    }

    /// <summary>Predicts conditional means given a mapped local design for every fitted block in order.</summary>
    /// <param name="rows">Population predictors transformed with <see cref="Schema"/>.</param>
    /// <param name="varying">One mapping from <see cref="FittedGroupEffects.ForRows"/> per block, in the
    /// order of <see cref="Varying"/> and with the same row order as the population predictors.</param>
    /// <param name="offset">An offset of the training kind per row, or null if the model has none.</param>
    /// <returns>Means including the fitted group deviations, on the response scale.</returns>
    /// <exception cref="ArgumentException">Schemas, groups, shared inputs, row counts or offsets disagree.</exception>
    /// <exception cref="InvalidOperationException">In a Gaussian model with offsets, the population terms almost cancel with
    /// the offset or each other, leaving too few digits before adding the group deviations.</exception>
    /// <exception cref="OverflowException">The predictor or mean overflows for a row with complete inputs.</exception>
    /// <example>
    /// Compare the predictions for schools 1 and 4 with the shared population mean.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
    /// var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
    ///     categories: new CategorySet&lt;int&gt;([1, 2, 3, 4]));
    /// var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
    /// var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
    /// var subset = spec.SelectRows([0, 9]);
    /// var local = subset.Varying[0];
    /// var mapped = fit.Varying[0].ForRows(local.Design, local.Groups);
    /// var known = fit.PredictMean(subset.Design, [mapped]); // About 1.15 and 6.85
    /// var shared = fit.PredictPopulationMean(subset.Design); // 4 for both
    /// </code>
    /// </example>
    public double[] PredictMean(DesignMatrix rows, ReadOnlySpan<GroupPredictionRows> varying, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        RegressionSpec.ValidateRows(Schema, Summary.IsLogExposure, rows, offset);
        if (varying.Length != Varying.Count)
        {
            throw new ArgumentException("Supply one group mapping per fitted block.", nameof(varying));
        }

        for (var j = 0; j < varying.Length; j++)
        {
            var current = varying[j];
            if (current is null || current.Effects != Varying[j] || current.Design.RowCount != rows.RowCount)
            {
                throw new ArgumentException($"Mismatched block or rows at position {j}.", nameof(varying));
            }

            current.CheckSharedInputs(rows);
            foreach (var previous in varying[..j])
            {
                if (current.Groups.Name == previous.Groups.Name && !current.Groups.Codes.SequenceEqual(previous.Groups.Codes))
                {
                    throw new ArgumentException("Conflicting group memberships.", nameof(varying));
                }

                previous.Groups.ValidateRows(current.Design);
                current.CheckSharedInputs(previous.Design);
            }
        }

        return Predict(rows, varying, offset is null ? default : offset.Values, Coefficients.AsReadOnlySpan(), ResidualScale);
    }

    // A second search can confirm this fit. Its iterations count too.
    internal void SetIterations(int iterations) => Summary = Summary with { Iterations = iterations };

    // Counts have no residual variance, so their predictions accept every offset.
    private double ResidualScale => Summary.Link == Link.Identity ? Math.Sqrt(Dispersion) : double.PositiveInfinity;

    // Without offsets, the span is empty.
    private double[] Predict(DesignMatrix rows, ReadOnlySpan<GroupPredictionRows> varying, ReadOnlySpan<double> offsets,
        ReadOnlySpan<double> beta, double residualScale = double.PositiveInfinity)
    {
        var result = new double[rows.RowCount];
        for (var i = 0; i < result.Length; i++)
        {
            var eta = PinnedPrimitives.Dot(rows.RowSpan(i), beta);
            var loses = false;
            if (!offsets.IsEmpty)
            {
                eta += offsets[i];
                loses = RegressionSpec.LosesDigits(rows.RowSpan(i), beta, eta, residualScale);
            }

            foreach (var block in varying)
            {
                var modes = block.Effects.Modes;
                var group = block.Groups.Codes[i];
                for (var j = 0; j < block.Design.ColumnCount; j++)
                {
                    eta += block.Design[i, j] * modes[group, j];
                }
            }

            if (!double.IsFinite(eta))
            {
                if (!HasMissingInput(i, rows, varying, offsets))
                {
                    throw new OverflowException($"The predictor overflowed at row {i}.");
                }

                result[i] = double.NaN;
                continue;
            }

            if (loses)
            {
                throw RegressionSpec.LostDigits(i);
            }

            result[i] = RegressionSpec.Mean(Summary.Link, eta);
            if (!double.IsFinite(result[i]))
            {
                throw new OverflowException($"The prediction overflowed at row {i}.");
            }
        }

        return result;
    }

    private static bool HasMissingInput(int i, DesignMatrix rows, ReadOnlySpan<GroupPredictionRows> varying, ReadOnlySpan<double> offsets)
    {
        if (rows.RowSpan(i).Contains(double.NaN) || (!offsets.IsEmpty && double.IsNaN(offsets[i])))
        {
            return true;
        }

        foreach (var block in varying)
        {
            if (block.Design.RowSpan(i).Contains(double.NaN))
            {
                return true;
            }
        }

        return false;
    }
}
