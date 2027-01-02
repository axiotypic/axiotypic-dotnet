// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A fitted regression reduced to what predictions need, with a small file of its own.</summary>
/// <remarks>
/// <para>
/// Create one with <c>ToPredictor</c> on a fit from Axiotypic.Statistics.Regression, or on a compiled model from
/// Axiotypic.Statistics.Bayesian with its draws. A program that only loads and predicts needs this package and not those.
/// </para>
/// <para>
/// From a fit, a prediction is the mean at the estimated coefficients. It has the same bits as <c>PredictMean</c> on the fit,
/// before and after a save. From a Bayesian posterior, it averages the means using the weight of each draw. For example,
/// two equally weighted draws with log odds of 0 and 2 give probabilities of 0.5 and 0.881, with an average of 0.690.
/// The average log odds of 1 would give 0.731.
/// </para>
/// <para>
/// A row with a missing number or category gives NaN. An unknown category, and a missing or unknown group, is an error that
/// names the column and the row. So is an exposure that is not positive.
/// </para>
/// <para>
/// The comparison with <c>PredictMean</c> holds within one process, also after a save and a load. In another process,
/// the last digits can depend on the processor, which of its instructions .NET uses, the operating system and the
/// version of .NET.
/// </para>
/// <para>
/// <see cref="PredictIntervals"/> adds two limits to each mean. They show how uncertain the mean is. A single new observation
/// varies more, because it also differs from its mean.
/// </para>
/// <para>A predictor never changes, so any number of threads can use it at once.</para>
/// </remarks>
public sealed partial class RegressionPredictor : IFramePredictor
{
    private readonly PredictorState _state;
    private readonly GaussianErrors? _errors;

    internal RegressionPredictor(PredictorState state)
    {
        _state = state;
        if (state is { Link: Link.Identity, Covariance: { } covariance })
        {
            _errors = new GaussianErrors(state.Solver, state.Coefficients, covariance.Factor ?? default, covariance.ResidualNorm,
                covariance.DegreesOfFreedom);
        }

        Inputs = ImmutableCollectionsMarshal.AsImmutableArray(state.ListInputs());
        (Family, DefaultScale) = state.Link switch
        {
            Link.Identity => (Family.Gaussian, PredictionScale.Mean),
            Link.Logit => (Family.Binomial, PredictionScale.Probability),
            _ => (Family.Poisson, PredictionScale.ExpectedCount),
        };
    }

    /// <summary>Gets the family of the response.</summary>
    public Family Family { get; }

    /// <summary>Gets the link from the mean to the linear predictor.</summary>
    public Link Link => _state.Link;

    /// <summary>Gets the name of the response, or null if the fit did not know it.</summary>
    public string? ResponseName => _state.ResponseName;

    /// <summary>Lists the predictors, groups, offset or exposure and trials in that order, each column once.</summary>
    /// <remarks>
    /// Only <see cref="PredictionScale.ExpectedSuccesses"/> reads the trials, and
    /// <see cref="PredictionScale.Rate"/> does not read the exposure.
    /// </remarks>
    public IReadOnlyList<PredictorInput> Inputs { get; }

    /// <summary>Gets the scale of a prediction for which the caller names none.</summary>
    /// <remarks>
    /// It is <see cref="PredictionScale.Mean"/> for a Gaussian response, <see cref="PredictionScale.Probability"/> for a binomial
    /// one and <see cref="PredictionScale.ExpectedCount"/> for a Poisson one.
    /// </remarks>
    public PredictionScale DefaultScale { get; }

    /// <summary>Gets whether the predictor comes from one set of estimates or from the draws of a posterior.</summary>
    public PredictorSource Source => _state.Posterior is null ? PredictorSource.Estimate : PredictorSource.Posterior;

    /// <summary>Gets the number of draws of a posterior, or zero for an estimate.</summary>
    /// <remarks>It counts the draws of all chains, without those that had a weight of zero.</remarks>
    public int DrawCount => _state.Posterior?.DrawCount ?? 0;

    /// <summary>Gets what the predictor records about the sampling of a posterior, or null for an estimate.</summary>
    public PosteriorChecks? PosteriorChecks => _state.Posterior?.Checks;

    /// <summary>Gets whether an estimate has the covariance of its coefficients, which its intervals need.</summary>
    /// <remarks>It is false for a mixed fit, for a Gaussian fit without residual degrees of freedom, and after
    /// <see cref="PredictorOptions.IncludeCovariance"/> was false. It is also false for a posterior, because the draws show the
    /// uncertainty.</remarks>
    public bool HasCovariance => _state.Covariance is not null;

    /// <summary>Gets whether the estimated covariance of any group effects was near a rank boundary. False without groups and for a
    /// posterior.</summary>
    /// <remarks>Such a fit can still predict well. But one of its variances is close to zero, or two effects are close to
    /// perfectly correlated, so check the full fit.</remarks>
    public bool IsSingular => _state.IsSingular;

    /// <summary>Gets the facts that the caller stored with the predictor, or null for none.</summary>
    public PredictorLabel? Label => _state.Label;

    /// <summary>Gets the version of Axiotypic that made the predictor. A later save keeps it.</summary>
    public string LibraryVersion => _state.LibraryVersion;

    /// <summary>Gets what the file keeps from the training rows, which is always <see cref="SavedTrainingData.None"/>.</summary>
    /// <remarks>
    /// That does not make the file anonymous. It has the category and group keys, which can name a person. If a group had one
    /// row, its effect describes that row. The file of a Gaussian estimate can hold one training response and one value of each
    /// predictor exactly.
    /// </remarks>
    public SavedTrainingData TrainingData { get; } = SavedTrainingData.None;

    /// <summary>Writes this predictor to a stream as one complete file, and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing if the predictor cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">An input type or a comparer has no saved form, a number is not finite, or the
    /// file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        PredictorFormat.Save(destination, _state, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved predictor to the end of a stream, and leaves the stream open.</summary>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown format or version, or exceeds a limit.</exception>
    public static RegressionPredictor Load(Stream source, SavedFileLimits? limits = null) =>
        new(PredictorFormat.Load(source, limits ?? SavedFileLimits.Default));

    /// <summary>Predicts each row on <see cref="DefaultScale"/>. A frame with the columns and no rows gives an empty array.</summary>
    /// <remarks>A model with only an intercept takes the number of rows from the frame, which then needs a column.</remarks>
    /// <param name="data">The frame.</param>
    /// <exception cref="ArgumentException">A column is missing, appears twice or has the wrong type. Or a value is not finite, or is
    /// an unknown category, a missing or unknown group, or an exposure that is not positive.</exception>
    /// <exception cref="InvalidOperationException">The terms of a row of a Gaussian estimate with groups almost cancel, with its offset
    /// or with each other, and a coefficient does not have enough digits for what is left.</exception>
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double.</exception>
    public double[] Predict(IReadOnlyDataFrame data) => Predict(data, DefaultScale);

    /// <summary>Predicts each row on a scale. A frame with the columns and no rows gives an empty array.</summary>
    /// <remarks>
    /// Every family has <see cref="PredictionScale.LinearPredictor"/> and its <see cref="DefaultScale"/>. A binomial model also
    /// has <see cref="PredictionScale.ExpectedSuccesses"/> if it knows the column of the trials. A Poisson model with exposures
    /// also has <see cref="PredictionScale.Rate"/>, for an exposure of one.
    /// </remarks>
    /// <param name="data">The frame.</param>
    /// <param name="scale">The scale.</param>
    /// <exception cref="ArgumentException">The model does not have the scale, or <see cref="Predict(IReadOnlyDataFrame)"/> would
    /// refuse the frame. For expected successes, a number of trials can also be negative or have a fraction.</exception>
    /// <exception cref="InvalidOperationException">The terms of a row of a Gaussian estimate with groups almost cancel, with its offset
    /// or with each other, and a coefficient does not have enough digits for what is left.</exception>
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double.</exception>
    public double[] Predict(IReadOnlyDataFrame data, PredictionScale scale)
    {
        ArgumentNullException.ThrowIfNull(data);
        CheckScale(scale);
        return Predict(new FrameColumnIndex(data, nameof(data)), scale);
    }

    /// <summary>Writes the numbers that <see cref="Predict(IReadOnlyDataFrame)"/> gives, or nothing if a row fails.</summary>
    /// <param name="data">The frame.</param>
    /// <param name="destination">One element for each row.</param>
    /// <exception cref="ArgumentException">The destination has the wrong length, or <see cref="Predict(IReadOnlyDataFrame)"/>
    /// would refuse the frame.</exception>
    /// <exception cref="InvalidOperationException">The terms of a row of a Gaussian estimate with groups almost cancel, with its offset
    /// or with each other, and a coefficient does not have enough digits for what is left.</exception>
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double.</exception>
    public void PredictInto(IReadOnlyDataFrame data, Span<double> destination) => PredictInto(data, destination, DefaultScale);

    /// <summary>Writes the numbers that <see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/> gives, or nothing if a row fails.</summary>
    /// <param name="data">The frame.</param>
    /// <param name="destination">One element for each row.</param>
    /// <param name="scale">The scale.</param>
    /// <exception cref="ArgumentException">The destination has the wrong length, or
    /// <see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/> would refuse the frame or the scale.</exception>
    /// <exception cref="InvalidOperationException">The terms of a row of a Gaussian estimate with groups almost cancel, with its offset
    /// or with each other, and a coefficient does not have enough digits for what is left.</exception>
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double.</exception>
    public void PredictInto(IReadOnlyDataFrame data, Span<double> destination, PredictionScale scale)
    {
        ArgumentNullException.ThrowIfNull(data);
        CheckScale(scale);
        var frame = new FrameColumnIndex(data, nameof(data));
        if (destination.Length != frame.RowCount)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        Predict(frame, scale).CopyTo(destination);
    }

    /// <summary>Predicts each row in every draw of a posterior, on <see cref="DefaultScale"/>.</summary>
    /// <remarks><see cref="Predict(IReadOnlyDataFrame)"/> gives the weighted average of these numbers for each row.</remarks>
    /// <param name="data">The frame.</param>
    /// <exception cref="InvalidOperationException">The predictor comes from an estimate, which has no draws.</exception>
    /// <exception cref="ArgumentException"><see cref="Predict(IReadOnlyDataFrame)"/> would refuse the frame, or the result does
    /// not fit in one array.</exception>
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double in some
    /// draw.</exception>
    public PredictionDraws PredictDraws(IReadOnlyDataFrame data) => PredictDraws(data, DefaultScale);

    /// <summary>Predicts each row in every draw of a posterior, on a scale.</summary>
    /// <remarks>
    /// Use it for a summary of your own, such as the chance that a mean is above a limit. The result takes 8 bytes for each row
    /// and draw.
    /// </remarks>
    /// <param name="data">The frame.</param>
    /// <param name="scale">The scale.</param>
    /// <exception cref="InvalidOperationException">The predictor comes from an estimate, which has no draws.</exception>
    /// <exception cref="ArgumentException"><see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/> would refuse the frame or
    /// the scale, or the result does not fit in one array.</exception>
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double in some
    /// draw.</exception>
    public PredictionDraws PredictDraws(IReadOnlyDataFrame data, PredictionScale scale)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (_state.Posterior is not { } posterior)
        {
            throw new InvalidOperationException("This predictor comes from an estimate, which has no draws. Use Predict.");
        }

        CheckScale(scale);
        var index = new FrameColumnIndex(data, nameof(data));
        if ((long)index.RowCount * posterior.DrawCount > Array.MaxLength)
        {
            throw new ArgumentException($"{index.RowCount} rows in {posterior.DrawCount} draws do not fit in one array. " +
                "Predict fewer rows at a time.", nameof(data));
        }

        var frame = new PredictorFrame(_state, index, scale);
        var values = new double[frame.RowCount * posterior.DrawCount];
        for (var i = 0; i < frame.RowCount; i++)
        {
            var draws = values.AsSpan(i * posterior.DrawCount, posterior.DrawCount);
            if (!PredictRow(posterior, frame, i, scale, draws))
            {
                draws.Fill(double.NaN);
            }
        }

        return new PredictionDraws(values, frame.RowCount, posterior.DrawCount, scale, posterior.Weights);
    }

    private void CheckScale(PredictionScale scale, string parameter = "scale")
    {
        var problem = scale switch
        {
            PredictionScale.LinearPredictor => null,
            PredictionScale.Mean or PredictionScale.Probability or PredictionScale.ExpectedCount when scale == DefaultScale => null,
            PredictionScale.ExpectedSuccesses when Family == Family.Binomial => _state.Trials is not null ? null
                : $"Expected successes need a column with the number of trials. Name it in {nameof(PredictorOptions)}." +
                    $"{nameof(PredictorOptions.TrialsColumn)} when you create the predictor.",
            PredictionScale.Rate when Family == Family.Poisson => _state.IsLogExposure ? null
                : "A rate needs a model with exposures.",
            _ => $"A model with a {Family} response does not have the scale {scale}.",
        };
        if (problem is not null)
        {
            throw new ArgumentException(problem, parameter);
        }
    }

    private double[] Predict(FrameColumnIndex data, PredictionScale scale)
    {
        var frame = new PredictorFrame(_state, data, scale);
        var results = new double[frame.RowCount];
        if (_state.Posterior is { } posterior)
        {
            var draws = new double[posterior.DrawCount];
            for (var i = 0; i < results.Length; i++)
            {
                results[i] = PredictRow(posterior, frame, i, scale, draws) ? posterior.Average(draws, scale) : double.NaN;
                CheckPrediction(!double.IsInfinity(results[i]), i);
            }

            return results;
        }

        var residualScale = _state is { Effects.Count: > 0, ResidualScale: { } deviation } ? deviation : double.PositiveInfinity;
        var row = frame.Row;
        for (var i = 0; i < results.Length; i++)
        {
            if (frame.Read(i))
            {
                results[i] = double.NaN;
                continue;
            }

            var predictor = Evaluate(row.Population, row.Offset);
            var loses = row.Offset is not null &&
                RegressionSpec.LosesDigits(row.Population, _state.Coefficients.Span, predictor, residualScale);
            for (var b = 0; b < row.Blocks.Length; b++)
            {
                var columns = row.Blocks[b];
                var effects = _state.Effects[b].Span.Slice(row.Groups[b] * columns.Length, columns.Length);
                for (var j = 0; j < columns.Length; j++)
                {
                    predictor += columns[j] * effects[j];
                }
            }

            CheckPredictor(double.IsFinite(predictor), i);
            if (loses)
            {
                throw RegressionSpec.LostDigits(i);
            }

            results[i] = Restore(predictor, scale, frame.Trials, i);
            CheckPrediction(!double.IsInfinity(results[i]), i);
        }

        return results;
    }

    /// <summary>Predicts one row in each draw, or returns false if the row has a missing value.</summary>
    private bool PredictRow(PredictorPosterior posterior, PredictorFrame frame, int index, PredictionScale scale, Span<double> draws)
    {
        if (frame.Read(index))
        {
            return false;
        }

        posterior.Evaluate(frame.Row, 0, draws);
        CheckPredictor(VectorKernels.AllFinite(draws), index);
        if (scale != PredictionScale.LinearPredictor)
        {
            foreach (ref var value in draws)
            {
                value = Restore(value, scale, frame.Trials, index);
            }

            CheckPrediction(VectorKernels.AllFinite(draws), index);
        }

        return true;
    }

    private static void CheckPredictor(bool isFinite, int row)
    {
        if (!isFinite)
        {
            throw new OverflowException($"The predictor overflowed at row {row}.");
        }
    }

    private static void CheckPrediction(bool isFinite, int row)
    {
        if (!isFinite)
        {
            throw new OverflowException($"The prediction overflowed at row {row}.");
        }
    }

    // Each kind of fit adds its products in its own way, and the last bit can depend on it. See PredictMean of the fits.
    private double Evaluate(ReadOnlySpan<double> row, double? offset)
    {
        if (_state.Solver is { } solver)
        {
            var predictors = solver.HasIntercept ? row[1..] : row;
            var prediction = solver.Predict(predictors);
            return offset is { } number ? solver.AddOffset(prediction, predictors, number) : prediction;
        }

        var sum = _state.Effects.Count == 0 ? NumericInput.Dot(row, _state.Coefficients.Span)
            : PinnedPrimitives.Dot(row, _state.Coefficients.Span);
        return offset is { } added ? sum + added : sum;
    }

    private double Restore(double predictor, PredictionScale scale, Counts? trials, int row)
    {
        if (scale == PredictionScale.LinearPredictor)
        {
            return predictor;
        }

        var mean = RegressionSpec.Mean(Link, predictor);
        return trials is null ? mean : RegressionSpec.ExpectedSuccesses(mean, predictor, trials.Values[row]);
    }
}
