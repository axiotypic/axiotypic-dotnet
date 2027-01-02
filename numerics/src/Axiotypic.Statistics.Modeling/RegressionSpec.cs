// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A population design, response, link, optional offset and varying coefficients.</summary>
/// <remarks>
/// The design describes the predictors, the response holds the observations, and the link relates
/// their mean to the linear predictor. A specification defines a model before fitting. To explore
/// a choice of coefficients, bind them with <see cref="DesignSchema.BindCoefficients"/>. Use a
/// regression or Bayesian fitting method to learn coefficients from observations.
/// </remarks>
public sealed class RegressionSpec
{
    /// <summary>Binds observations to their design, compatible link and optional offset.</summary>
    /// <param name="design">One row per observation, with predictors in coefficient order.</param>
    /// <param name="response">Outcomes in the same order as the design rows.</param>
    /// <param name="link">Identity for Gaussian, logit for binomial or log for Poisson observations.</param>
    /// <param name="offset">A known contribution per row, or null for none. Log exposure requires a Poisson model.</param>
    /// <exception cref="ArgumentException">The link or exposure is incompatible, row counts differ
    /// or the same name identifies conflicting inputs.</exception>
    public RegressionSpec(DesignMatrix design, Response response, Link link, Offset? offset = null)
        : this(design, response, link, offset, null, null)
    {
    }

    private RegressionSpec(DesignMatrix design, Response response, Link link, Offset? offset, int[]? fullColumns,
        IReadOnlyList<MissingObservation>? originalMissing, IReadOnlyList<VaryingBlock>? varying = null)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(response);
        var expected = response.Family switch
        {
            Family.Gaussian => Link.Identity,
            Family.Binomial => Link.Logit,
            Family.Poisson => Link.Log,
            _ => throw new ArgumentException("Unknown response family.", nameof(response)),
        };
        if (link != expected)
        {
            throw new ArgumentException($"Use the {expected} link for {response.Family} data.", nameof(link));
        }

        if (offset is { IsLogExposure: true } && link != Link.Log)
        {
            throw new ArgumentException("An exposure requires the log link.", nameof(offset));
        }

        if (response.Count != design.RowCount)
        {
            throw new ArgumentException("Supply one observation per design row.", nameof(response));
        }

        var counts = response as BinomialResponse;
        if (counts?.TrialsName is { } trials &&
            (offset?.Name == trials || design.Schema.Inputs.Any(input => input.Name == trials)))
        {
            throw new ArgumentException($"Duplicate input '{MessageText.Describe(trials)}'.", nameof(response));
        }

        if (design.Schema.Inputs.Any(input => input.Name == response.Name))
        {
            throw new ArgumentException($"Duplicate input '{MessageText.Describe(response.Name)}'.", nameof(response));
        }

        if (offset is not null && (offset.Name == response.Name || design.Schema.Inputs.Any(input => input.Name == offset.Name)))
        {
            throw new ArgumentException($"Duplicate input '{MessageText.Describe(offset.Name)}'.", nameof(offset));
        }

        CheckOffsetLength(design, offset);
        Design = design;
        Response = response;
        Link = link;
        Offset = offset;
        FullColumnIndices = ImmutableCollectionsMarshal.AsImmutableArray(
            fullColumns ?? Enumerable.Range(0, design.ColumnCount).ToArray());

        Varying = varying ?? [];
        foreach (var block in Varying)
        {
            var name = block.Uses(response.Name) ? response.Name : counts?.TrialsName;
            if (name is not null && block.Uses(name))
            {
                throw new ArgumentException($"Duplicate input '{MessageText.Describe(name)}'.", nameof(response));
            }

            if (offset is not null && block.Uses(offset.Name))
            {
                throw new ArgumentException($"Duplicate input '{MessageText.Describe(offset.Name)}'.", nameof(offset));
            }
        }

        if (originalMissing is not null)
        {
            Missing = originalMissing;
            return;
        }

        var missing = new List<MissingObservation>(design.Missing);
        for (var i = 0; i < design.RowCount; i++)
        {
            var missingResponse = response switch
            {
                GaussianResponse gaussian => double.IsNaN(gaussian.Values[i]),
                PoissonResponse poisson => poisson.Missing[i],
                _ => counts!.MissingSuccesses[i],
            };
            if (missingResponse)
            {
                missing.Add(new(response.Name, i));
            }

            if (counts is not null && counts.MissingTrials[i])
            {
                missing.Add(new(counts.TrialsName!, i));
            }

            if (offset is not null && double.IsNaN(offset.Values[i]))
            {
                missing.Add(new(offset.Name, i));
            }
        }

        foreach (var block in Varying)
        {
            missing.AddRange(block.Design.Missing);
        }

        Missing = Varying.Count == 0 ? missing.ToImmutableArray() : missing.Distinct().ToImmutableArray();
    }

    /// <summary>Gets the population design in observation order.</summary>
    public DesignMatrix Design { get; }
    /// <summary>Gets the ordered varying blocks. Ordinary specifications have none.</summary>
    public IReadOnlyList<VaryingBlock> Varying { get; }

    /// <summary>Adds one block of group-specific deviations without changing the population design.</summary>
    /// <param name="groups">One key per observation. Rows with the same key share deviations.</param>
    /// <param name="design">Local intercept or continuous main effects in the same observation order.</param>
    /// <param name="covariance">Whether the deviations in this block can be correlated.</param>
    /// <returns>A new specification with the additional block.</returns>
    /// <exception cref="ArgumentException">Rows, names, group assignments or transformations conflict,
    /// a local term is unsupported, or the same group effect already exists.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The covariance choice is unknown.</exception>
    /// <example>
    /// Each school has a deviation from the shared intercept. Pupils in the same school share that
    /// deviation. A mixed-model solver can estimate how much these intercepts vary.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var school = Series.Create(["A", "A", "B", "B"], name: "school");
    /// var groups = GroupIndex.Create(school, ["A", "B"]);
    /// var ones = new DesignMatrixBuilder(4).Intercept().Build();
    /// var scores = Response.Gaussian([2d, 4, 5, 7]);
    /// var shared = new RegressionSpec(ones, scores, Link.Identity);
    /// var mixed = shared.WithVarying(groups, ones);
    /// </code>
    /// </example>
    public RegressionSpec WithVarying(GroupIndex groups, DesignMatrix design,
        Covariance covariance = Covariance.Unstructured)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(design);
        if (!Enum.IsDefined(covariance))
        {
            throw new ArgumentOutOfRangeException(nameof(covariance));
        }

        VaryingBlock.Validate(this, groups, design);
        var blocks = CopyBlocks().Append(new VaryingBlock(groups, design, covariance)).ToImmutableArray();
        var missing = Missing.Concat(design.Missing).Distinct().ToImmutableArray();
        return new RegressionSpec(Design, Response, Link, Offset, FullColumnIndices.ToArray(), missing, blocks);
    }

    private IEnumerable<VaryingBlock> CopyBlocks() =>
        Varying.Select(b => new VaryingBlock(b.Groups, b.Design, b.Covariance));

    /// <summary>Gets the observed response.</summary>
    public Response Response { get; }
    /// <summary>Gets the link relating the mean to the linear predictor.</summary>
    public Link Link { get; }
    /// <summary>Gets the fixed training offset, if supplied.</summary>
    public Offset? Offset { get; }
    /// <summary>Gets missing coordinates from the original specification, including any removed terms.</summary>
    public IReadOnlyList<MissingObservation> Missing { get; }
    /// <summary>Gets each retained column's position in the original design, including after successive reductions.</summary>
    public IReadOnlyList<int> FullColumnIndices { get; }

    /// <summary>Evaluates Xβ plus the original offset for each training row, before applying the inverse link.</summary>
    /// <remarks>
    /// For each row, multiply each design entry by the matching coefficient and add the products.
    /// The offset, if any, is then added once. For a binomial model this gives log odds. To get
    /// probabilities, use <see cref="PredictMean(CoefficientVector)"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The coefficients belong to another schema.</exception>
    /// <exception cref="InvalidOperationException">The specification requires group effects.</exception>
    /// <exception cref="OverflowException">The predictor overflows for a row with complete inputs.</exception>
    public double[] LinearPredictor(CoefficientVector coefficients) => LinearPredictor(Design, coefficients, Offset);

    /// <summary>Evaluates Xβ plus the supplied offset for each new row, before applying the inverse link.</summary>
    /// <param name="rows">Rows encoded with the training schema.</param>
    /// <param name="coefficients">Coefficients bound to the training schema.</param>
    /// <param name="offset">Fresh offsets of the same kind as in training. Omit them if training used none.</param>
    /// <exception cref="ArgumentException">The schema or offsets do not match the specification or rows.</exception>
    /// <exception cref="InvalidOperationException">The specification requires group effects.</exception>
    /// <exception cref="OverflowException">The predictor overflows for a row with complete inputs.</exception>
    public double[] LinearPredictor(DesignMatrix rows, CoefficientVector coefficients, Offset? offset = null) =>
        EvaluateRows(rows, coefficients, offset, Link.Identity);

    /// <summary>Applies the inverse link to one linear predictor, including any offset already in it.</summary>
    /// <returns>
    /// The predictor itself for the identity link, its exponential for the log link, or a probability per trial
    /// for the logit link. A missing value propagates as NaN. An exponential can overflow to positive infinity.
    /// </returns>
    public double InverseLink(double linearPredictor) => Mean(Link, linearPredictor);

    /// <summary>Evaluates the response mean (probability per trial for binomial data) on the training rows with their original offsets.</summary>
    /// <remarks>
    /// A Gaussian model gives expected measurements. A binomial model gives probabilities, so multiply
    /// by each row's trial count to get expected successes. Poisson predictions are expected counts
    /// and already include any exposure.
    /// </remarks>
    /// <exception cref="ArgumentException">The coefficients belong to another schema.</exception>
    /// <exception cref="InvalidOperationException">The specification requires group effects.</exception>
    /// <exception cref="OverflowException">The predictor or the expected count overflows for a row with complete inputs.</exception>
    /// <example>
    /// Log odds of zero correspond to a probability of one half. With ten trials that is five expected
    /// successes, even if the observed number differs.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var ones = new DesignMatrixBuilder(2).Intercept().Build();
    /// var counts = Response.Binomial([4, 6], 10);
    /// var spec = new RegressionSpec(ones, counts, Link.Logit);
    /// var beta = ones.Schema.BindCoefficients([0]);
    /// double probability = spec.PredictMean(beta)[0]; // 0.5
    /// double expected = counts.Trials[0] * probability; // 5
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let ones = DesignMatrixBuilder(2).Intercept().Build()
    /// let counts = Response.Binomial(ReadOnlySpan [| 4; 6 |], 10)
    /// let spec = RegressionSpec(ones, counts, Link.Logit)
    /// let beta = ones.Schema.BindCoefficients(ReadOnlySpan [| 0. |])
    /// let probability = spec.PredictMean(beta)[0] // 0.5
    /// let expected = float counts.Trials[0] * probability // 5
    /// </code>
    /// </example>
    public double[] PredictMean(CoefficientVector coefficients) => PredictMean(Design, coefficients, Offset);

    /// <summary>Evaluates the response mean (probability per trial for binomial data) on new rows. Supply new offsets when the model uses them.</summary>
    /// <exception cref="ArgumentException">The schema or offsets do not match the specification or rows.</exception>
    /// <exception cref="InvalidOperationException">The specification requires group effects.</exception>
    /// <exception cref="OverflowException">The predictor or the expected count overflows for a row with complete inputs.</exception>
    public double[] PredictMean(DesignMatrix rows, CoefficientVector coefficients, Offset? offset = null) =>
        EvaluateRows(rows, coefficients, offset, Link);

    private double[] EvaluateRows(DesignMatrix rows, CoefficientVector coefficients, Offset? offset, Link link)
    {
        ValidatePrediction(rows, coefficients, offset);
        return PredictMean(rows, coefficients, link, offset);
    }

    /// <summary>Checks the arguments of a prediction whose rows <see cref="LinearPredictorInto"/> then evaluates in blocks.</summary>
    internal void ValidatePrediction(DesignMatrix rows, CoefficientVector coefficients, Offset? offset)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        ValidatePrediction(rows, offset);
        if (coefficients.Schema != Design.Schema)
        {
            throw new ArgumentException("The coefficients belong to another schema.", nameof(coefficients));
        }
    }

    /// <summary>Evaluates Xβ for consecutive rows, so that a caller can check for cancellation between blocks.</summary>
    internal static void LinearPredictorInto(DesignMatrix rows, CoefficientVector coefficients, int start, Span<double> destination) =>
        PredictMeanInto(rows, coefficients, Link.Identity, null, start, destination);

    // Regression also calls this for a fit that was loaded from a file and has no specification.
    internal static double[] PredictMean(DesignMatrix rows, CoefficientVector coefficients, Link link, Offset? offset)
    {
        var result = new double[rows.RowCount];
        PredictMeanInto(rows, coefficients, link, offset, 0, result);
        return result;
    }

    private static void PredictMeanInto(DesignMatrix rows, CoefficientVector coefficients, Link link, Offset? offset,
        int start, Span<double> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            var index = start + i;
            var row = rows.RowSpan(index);
            var product = NumericInput.Dot(row, coefficients.AsReadOnlySpan());
            var predictor = offset is null ? product : product + offset.Values[index];
            if (!double.IsFinite(predictor) && !row.Contains(double.NaN)
                && (offset is null || !double.IsNaN(offset.Values[index])))
            {
                throw new OverflowException($"The predictor overflowed at row {index}.");
            }

            destination[i] = Mean(link, predictor);
            if (double.IsInfinity(destination[i]))
            {
                throw new OverflowException($"The expected count overflowed at row {index}.");
            }
        }
    }

    /// <summary>Applies the inverse link. An expected count can overflow to infinity.</summary>
    internal static double Mean(Link link, double predictor)
    {
        if (link != Link.Logit)
        {
            return link == Link.Log ? Math.Exp(predictor) : predictor;
        }

        var tail = Math.Exp(-Math.Abs(predictor));
        return (predictor < 0 ? tail : 1) / (1 + tail);
    }

    /// <summary>Whether the rounding of the coefficients of a mixed model could change the mean of a row too much.</summary>
    /// <remarks>
    /// A mixed fit has one rounded number for each coefficient, and so do its files. If a very large offset made the coefficients
    /// large, the terms of a row can cancel, with its offset or with each other. The rounding of each term then stays in what is
    /// left. That is too much if it could be more than 0.01 residual standard deviations and also leaves fewer than about ten
    /// digits. A fit and a saved predictor both use this step, so they refuse the same rows. A row with a missing value has no
    /// mean, so check for one first.
    /// </remarks>
    /// <param name="row">The population predictors.</param>
    /// <param name="coefficients">The population coefficients.</param>
    /// <param name="mean">The sum of the population terms and the offset.</param>
    /// <param name="residualScale">The residual standard deviation, or infinity to accept every row.</param>
    internal static bool LosesDigits(ReadOnlySpan<double> row, ReadOnlySpan<double> coefficients, double mean, double residualScale)
    {
        if (double.IsPositiveInfinity(residualScale))
        {
            return false;
        }

        var size = 0.0;
        for (var j = 0; j < row.Length; j++)
        {
            size += Math.Abs(row[j] * coefficients[j]);
        }

        // The second test keeps a model that fits its response exactly. Its residuals are only rounding, so the first is too strict.
        const double Canceled = 1 << 20;
        return size * RegressionRounding.UnitRoundoff > RegressionRounding.Largest * residualScale && size > Canceled * Math.Abs(mean);
    }

    /// <summary>Creates the error for a row that <see cref="LosesDigits"/> refuses.</summary>
    internal static InvalidOperationException LostDigits(int row) => new(
        $"The terms of row {row} almost cancel, with its offset or with each other. A coefficient does not have enough digits for " +
        "what is left. Fit the model again with smaller offsets. For example, if the model has an intercept, subtract a common " +
        "number from every offset.");

    /// <summary>Multiplies a probability by the number of trials.</summary>
    internal static double ExpectedSuccesses(double probability, double logOdds, int trials)
    {
        if (trials <= 1 || double.IsNormal(probability))
        {
            return probability * trials;
        }

        // The probability has lost digits, or has become zero. In this tail it equals the exponential of the log odds, so apply
        // the trials between two halves of it, which stay in range.
        var half = Math.Exp(logOdds / 2);
        return (trials * half) * half;
    }

    /// <summary>Gets the fixed contribution to the predictor of one row, or zero without an offset.</summary>
    internal double OffsetAt(int row) => Offset is { } offset ? offset.Values[row] : 0;

    /// <summary>Checks schema identity and offset requirements for numeric and symbolic predictions.</summary>
    internal void ValidatePrediction(DesignMatrix rows, Offset? offset = null, string offsetName = "offset")
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Varying.Count != 0)
        {
            throw new InvalidOperationException("Specify the group effects for a hierarchical prediction.");
        }

        ValidatePopulationRows(rows, offset, offsetName);
    }

    /// <summary>Checks the population schema and offset only. Mixed models must also validate each local design and group map.</summary>
    internal void ValidatePopulationRows(DesignMatrix rows, Offset? offset = null, string offsetName = "offset")
        => ValidateRows(Design.Schema, Offset?.IsLogExposure, rows, offset, offsetName);

    // The second argument says whether the training offset came from exposures. It is null if there was no offset. The last
    // one is the caller's name for the offset, which an error gives.
    internal static void ValidateRows(DesignSchema schema, bool? isLogExposure, DesignMatrix rows, Offset? offset,
        string offsetName = "offset")
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Schema != schema)
        {
            throw new ArgumentException("Transform the prediction rows with the training schema.", nameof(rows));
        }

        if (isLogExposure is not null && offset is null)
        {
            throw new ArgumentException("Supply offsets for the prediction rows.", offsetName);
        }

        if (isLogExposure is null && offset is not null)
        {
            throw new ArgumentException("This specification has no offset.", offsetName);
        }

        if (offset?.IsLogExposure != isLogExposure)
        {
            throw new ArgumentException("Supply the same kind of offset as in training.", offsetName);
        }

        CheckOffsetLength(rows, offset, offsetName);
    }

    /// <summary>Copies complete rows in the supplied order, including repeats, using the fitted schema.</summary>
    /// <remarks>
    /// The design, response, trial counts and offsets follow the same zero-based indices. The original
    /// levels, coding, centers, scales and column indices remain fixed across resamples.
    /// </remarks>
    /// <param name="indices">Nonempty sequence of zero-based positions. For example, [2, 0, 2] takes
    /// the third row twice, with the first row in between.</param>
    /// <exception cref="InvalidOperationException">Any input in the source specification is missing,
    /// even in a row that you intend to leave out.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The selection is empty or a position is outside the data.</exception>
    public RegressionSpec SelectRows(ReadOnlySpan<int> indices)
    {
        if (Missing.Count != 0)
        {
            throw new InvalidOperationException("Row selection requires a complete specification.");
        }

        ArgumentOutOfRangeException.ThrowIfZero(indices.Length, nameof(indices));
        var design = Design.SelectRows(indices);
        var blocks = new VaryingBlock[Varying.Count];
        for (var i = 0; i < blocks.Length; i++)
        {
            blocks[i] = Varying[i].SelectRows(indices);
        }

        Response response = Response switch
        {
            GaussianResponse y => new GaussianResponse(y.Name, NumericInput.SelectRows(y.Values, indices), nameof(indices)),
            PoissonResponse y => new PoissonResponse(SelectCounts(y.Name, y.Counts, indices)),
            BinomialResponse y when y.TrialsName is null =>
                new BinomialResponse(SelectCounts(y.Name, y.Successes, indices), y.Trials[0]),
            BinomialResponse y => new BinomialResponse(SelectCounts(y.Name, y.Successes, indices),
                SelectCounts(y.TrialsName!, y.Trials, indices, y.TrialsType)),
        };

        return new RegressionSpec(design, response, Link, Offset?.SelectRows(indices), FullColumnIndices.ToArray(), null,
            ImmutableCollectionsMarshal.AsImmutableArray(blocks));
    }

    // Only the type of the trials matters later, for the column that a saved predictor reads.
    private static Counts SelectCounts(string name, ReadOnlySpan<int> values, ReadOnlySpan<int> indices, Type? itemType = null)
        => new(name, itemType ?? typeof(int), NumericInput.SelectRows(values, indices), new bool[indices.Length]);

    /// <summary>Replaces the outcome of a complete specification while retaining the fixed design and offsets.</summary>
    /// <remarks>Preserves original column indices across reductions. The replacement must use the same family.</remarks>
    /// <exception cref="InvalidOperationException">The original specification has missing inputs.</exception>
    /// <exception cref="ArgumentException">The new response has a different family or row count, or a name conflicts.</exception>
    public RegressionSpec WithResponse(Response response) => WithResponse(response, Offset);

    /// <summary>Replaces the outcome and the offsets.</summary>
    internal RegressionSpec WithResponse(Response response, Offset? offset)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (Missing.Count != 0)
        {
            throw new InvalidOperationException("Resampling requires a complete specification.");
        }

        if (response.Family != Response.Family)
        {
            throw new ArgumentException($"Supply {Response.Family} data, as in this specification.", nameof(response));
        }

        return new RegressionSpec(Design, response, Link, offset, FullColumnIndices.ToArray(), null,
            CopyBlocks().ToImmutableArray());
    }

    /// <summary>Removes a population term and its columns, preserving the other columns in their original order.</summary>
    /// <remarks>
    /// Use this to specify a smaller, nested model for comparison. Remove interactions before removing
    /// a main effect they use. The new specification retains the original response, offsets and list of
    /// missing inputs so the two models refer to the same observations. For a further reduction, look
    /// up the next term on the new schema.
    /// </remarks>
    /// <exception cref="ArgumentException">The term belongs to another schema, is the only remaining
    /// term or is required by a retained interaction.</exception>
    /// <example>
    /// Removing the interaction leaves both main effects. The smaller model has a shared slope
    /// for the two groups.
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    /// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
    ///
    /// let x = Series.Create([| 0.; 1.; 0.; 1. |], name = "x")
    /// let levels = CategorySet&lt;string&gt;([| "A"; "B" |])
    /// let group = Series.Create([| "A"; "A"; "B"; "B" |], name = "group", categories = levels)
    /// let y = Series.Create([| 1.; 2.; 3.; 5. |], name = "score")
    /// let full = Gaussian(y).On(Intercept + Cross(x, group))
    /// let interaction = full.Design.Schema.Interaction("x", "group")
    /// let reduced = full.Without interaction
    /// let columns = reduced.Design.ColumnCount // 3
    /// </code>
    /// </example>
    public RegressionSpec Without(Term term)
    {
        var schema = Design.Schema.Without(term, out var retained);
        var values = new double[checked(Design.RowCount * retained.Length)];
        for (var i = 0; i < Design.RowCount; i++)
        {
            var row = Design.RowSpan(i);
            for (var j = 0; j < retained.Length; j++)
            {
                values[(i * retained.Length) + j] = row[retained[j]];
            }
        }

        // Only a main effect takes its input with it.
        var removed = term.Inputs.Count == 1 ? term.Inputs[0].Name : null;
        var missing = Design.Missing.Where(item => item.Input != removed).ToList();
        var projected = new DesignMatrix(schema, Design.RowCount, values, missing);
        var indices = retained.Select(i => FullColumnIndices[i]).ToArray();
        return new RegressionSpec(projected, Response, Link, Offset, indices, Missing, CopyBlocks().ToImmutableArray());
    }

    private static void CheckOffsetLength(DesignMatrix design, Offset? offset, string offsetName = "offset")
    {
        if (offset is not null && offset.Count != design.RowCount)
        {
            throw new ArgumentException("Supply one fixed offset per design row.", offsetName);
        }
    }
}
