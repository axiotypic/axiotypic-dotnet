// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Explains how the original inputs of a fitted regression formula contribute to a prediction.</summary>
/// <remarks>
/// Use a <see cref="RegressionFit"/> from a regression formula. A <see cref="FittedFrameRidge"/>
/// uses a separate feature plan and is a different kind of predictor. Here each input is a
/// variable in the formula, even when it supplies several columns of the fitted design matrix.
/// </remarks>
public static class FormulaShap
{
    /// <summary>Computes exact Shapley values by comparing the query with equally weighted reference rows.</summary>
    /// <param name="fit">A fitted Gaussian, binomial or Poisson regression.</param>
    /// <param name="reference">A nonempty frame that defines the comparison. For example, use all training
    /// rows to compare with the training population or a subset to compare with a particular group.
    /// Each row has equal weight, regardless of any weights used in fitting.</param>
    /// <param name="rows">A nonempty frame of queries to explain. Both frames need complete values for the
    /// original predictor names and types. Column order can differ. Extra columns such as the response are ignored.</param>
    /// <param name="scale">Use Mean for Gaussian, Probability or ExpectedSuccesses for binomial, and ExpectedCount
    /// or, with log exposure, Rate for Poisson. LinearPredictor gives the Gaussian mean, log odds or log expected count.</param>
    /// <param name="offsets">An offset is a known amount added to the linear predictor. If the fit used fixed offsets,
    /// supply one finite value per query. Otherwise leave null.</param>
    /// <param name="exposure">One positive finite exposure in original units per query if the fit used log exposure,
    /// including for rates. Otherwise leave null.</param>
    /// <param name="trials">One nonnegative trial count per query for ExpectedSuccesses only.</param>
    /// <param name="limits">Positive limits on batch rows, total rows scored and storage, or null for the defaults.
    /// This method does not report progress.</param>
    /// <param name="cancellationToken">A token checked between prediction batches and during enumeration.</param>
    /// <returns>For each query, a base value, a prediction and one signed contribution per original input,
    /// all on the chosen scale.</returns>
    /// <remarks>
    /// <para>
    /// Start with the mean prediction across the reference rows. Replace one input at a time with
    /// its query value. Keep the other inputs together from the same reference row. The change in
    /// the mean when an input enters, averaged over every possible order, is its Shapley value.
    /// For two inputs, average the change when the input enters first and when it enters second.
    /// </para>
    /// <para>
    /// The fitted schema rebuilds indicators and interactions after each replacement. The model
    /// stays fixed. Comparisons can combine values rarely seen together. The contributions describe
    /// the prediction relative to the chosen reference and do not establish cause and effect.
    /// </para>
    /// <para>
    /// Each comparison uses the query's offset, exposure or trial count, including for the base value.
    /// Rates use one unit of exposure. Choose the scale before averaging. A change of 0.05 in success
    /// probability adds five percentage points. Over 20 trials this adds one expected success.
    /// A change of 0.05 in log odds has a different meaning.
    /// </para>
    /// <para>
    /// Exact enumeration uses all <c>2^p</c> subsets of the <c>p</c> original inputs. Each additional
    /// input doubles the subset count. The limit of 30 inputs applies even if you increase the work
    /// and storage budgets. Keep the frames and arrays unchanged until the method returns.
    /// </para>
    /// </remarks>
    /// <example>
    /// Explain a predicted score for a two-hour visit at site B. The fitted model adds 1.5
    /// per hour and 2 for site B. Relative to an average of one hour and half the visits at B,
    /// the contributions are 1.5 from hours and 1 from site.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// ReadOnlyDataFrame data =
    /// [
    ///     ReadOnlySeries.Create([0d, 2, 0, 2], "hours"),
    ///     ReadOnlySeries.Create(["A", "A", "B", "B"], "site"),
    ///     ReadOnlySeries.Create([2d, 4, 3, 7], "score")
    /// ];
    /// var hours = Formula.Continuous&lt;double&gt;("hours");
    /// var site = Formula.Categorical("site", Coding.Treatment("A"), ["A", "B"]);
    /// var spec = Formula.Gaussian("score").On(Formula.Intercept + hours + site).Bind(data);
    /// var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
    ///
    /// ReadOnlyDataFrame visit =
    /// [
    ///     ReadOnlySeries.Create([2d], "hours"),
    ///     ReadOnlySeries.Create(["B"], "site")
    /// ];
    /// var result = FormulaShap.Exact(fit, data, visit, PredictionScale.Mean);
    /// var effects = result.GetValues(0);
    /// double score = result.BaseValues[0] + effects[0] + effects[1]; // 4 + 1.5 + 1 = 6.5
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The fit or either frame is null.</exception>
    /// <exception cref="ArgumentException">An input, level, scale, offset, exposure, trial count or limit is invalid.</exception>
    /// <exception cref="InvalidOperationException">LinearPredictor was requested for a binomial or Poisson fit
    /// loaded without its training specification.</exception>
    /// <exception cref="NotSupportedException">There are more than 30 original inputs, an input type is unsupported
    /// or the request exceeds a work or storage limit.</exception>
    /// <exception cref="ArithmeticException">A prediction or contribution is outside the finite double range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static FormulaShapResult Exact(RegressionFit fit, IReadOnlyDataFrame reference, IReadOnlyDataFrame rows,
        PredictionScale scale, double[]? offsets = null, double[]? exposure = null, int[]? trials = null,
        ShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(rows);
        cancellationToken.ThrowIfCancellationRequested();
        var inputs = fit.Schema.Inputs.Count;
        if (inputs > 30)
        {
            throw new NotSupportedException("Exact enumeration supports at most 30 original inputs.");
        }

        var data = new FormulaRows(fit.Schema, reference, rows, cancellationToken);
        var n = data.QueryCount;
        var family = fit switch
        {
            GaussianFit => Family.Gaussian,
            BinomialFit => Family.Binomial,
            PoissonFit => Family.Poisson,
        };
        var queryScale = new QueryScale(family, scale, n, offsets, exposure, trials);
        var fullMask = (1 << inputs) - 1;
        var batch = CheckSize(data, fit.Schema, queryScale.SharedBase, limits ?? new ShapLimits());
        var values = new double[n * inputs];
        var baseValues = new double[n];
        var predictions = new double[n];
        (double Center, double Remainder) baseline = default;
        var effects = new ExactContributions(inputs);
        long evaluations = 0;
        long batches = 0;

        var context = new Query(fit, queryScale);
        for (var query = 0; query < n; query++)
        {
            if (inputs > 0 && (query == 0 || !queryScale.SharedBase))
            {
                baseline = Mean(0);
            }

            // Accumulate each mean with its rounding remainder before moving on to the next subset.
            for (var mask = 1; mask < fullMask; mask++)
            {
                effects.Add(mask, Mean(mask));
            }

            // When the formula has no inputs, the query is also the empty subset.
            var prediction = Mean(fullMask).Center;
            baseValues[query] = inputs == 0 ? prediction : baseline.Center;
            predictions[query] = prediction;
            effects.Finish(baseline, prediction, values.AsSpan(query * inputs, inputs), query);

            (double Center, double Remainder) Mean(int mask)
            {
                var count = mask == fullMask ? 1 : data.ReferenceCount;
                evaluations += count;
                return context.Mean(data, query, mask, count, batch, ref batches, cancellationToken);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new FormulaShapResult(scale, fit.Schema.Inputs.Select(input => input.Name).ToArray(),
            baseValues, predictions, values, data.ReferenceCount, evaluations, batches);
    }

    private static int CheckSize(FormulaRows data, DesignSchema schema, bool sharedBase, ShapLimits limits)
    {
        limits.CheckPositive(nameof(limits));

        var n = data.QueryCount;
        var b = data.ReferenceCount;
        var inputs = schema.Inputs.Count;
        var evaluations = data.Evaluations(sharedBase);
        if (evaluations > limits.MaxEvaluations)
        {
            throw new NotSupportedException($"Need {evaluations} scores. The limit is {limits.MaxEvaluations}.");
        }

        var batch = inputs == 0 ? 1 : Math.Min(b, limits.MaxBatchRows);
        var cells = (long)n * inputs;
        if (cells > Array.MaxLength || n > Array.MaxLength || (long)batch * schema.ColumnCount > Array.MaxLength)
        {
            throw new NotSupportedException("A prediction batch or result exceeds the maximum array length.");
        }

        // Include mixed inputs, the schema's numeric inputs and design, scores and two copies of any offset.
        var rowBytes = data.BytesPerRow + sizeof(double) * (inputs + (long)schema.ColumnCount + 3);
        var bytes = sizeof(double) * (cells + 2L * n) + ExactContributions.Bytes(inputs) +
            3L * IntPtr.Size * inputs + (Int128)batch * rowBytes;
        if (bytes > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need {bytes} bytes of array data. The limit is {limits.MaxBytes}.");
        }

        return batch;
    }

    private readonly record struct Query(RegressionFit Fit, QueryScale Scale)
    {
        internal (double Center, double Remainder) Mean(FormulaRows data, int query, int mask, int count,
            int batch, ref long batches, CancellationToken token)
        {
            var total = new CompensatedTotal();
            var first = 0;
            while (first < count)
            {
                token.ThrowIfCancellationRequested();
                var length = Math.Min(batch, count - first);
                var design = data.Transform(query, mask, first, length);
                var scores = Predict(design, query);
                for (var i = 0; i < length; i++)
                {
                    if (!double.IsFinite(scores[i]))
                    {
                        throw new OverflowException($"Nonfinite prediction for query {query}, subset {mask}, row {first + i}.");
                    }

                    total.Add(scores[i]);
                }

                batches++;
                first += length;
            }

            return total.Mean(count);
        }

        private double[] Predict(DesignMatrix design, int query)
        {
            var offset = Scale.BatchOffset(query, design.RowCount);
            if (Scale.Name == PredictionScale.LinearPredictor && Fit is CountFit)
            {
                return Fit.Specification.LinearPredictor(design, Fit.Coefficients, offset);
            }

            return Scale.ApplyTrials(Fit.PredictMean(design, offset), query, design, Fit.Coefficients, offset);
        }
    }
}
