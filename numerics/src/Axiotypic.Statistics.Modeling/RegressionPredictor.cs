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
/// Create one with <c>ToPredictor</c> on a fit from Axiotypic.Statistics.Regression. A program that only loads and predicts
/// needs this package and not that one. The numbers have the same bits as those of <c>PredictMean</c> on the fit, before and
/// after a save.
/// </para>
/// <para>
/// A row with a missing number or category gives NaN. An unknown category, and a missing or unknown group, is an error that
/// names the column and the row. So is an exposure that is not positive.
/// </para>
/// <para>A predictor never changes, so any number of threads can use it at once.</para>
/// </remarks>
public sealed class RegressionPredictor : IFramePredictor
{
    private readonly PredictorState _state;
    private readonly DesignSchema _population;

    internal RegressionPredictor(PredictorState state)
    {
        _state = state;
        _population = state.Schema.Population!;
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

    /// <summary>Gets the columns that a frame needs, each once: predictors, then groups, the offset or exposure, and the trials.</summary>
    /// <remarks>
    /// Two columns are not always read. Only <see cref="PredictionScale.ExpectedSuccesses"/> reads the trials, and
    /// <see cref="PredictionScale.Rate"/> does not read the exposure.
    /// </remarks>
    public IReadOnlyList<PredictorInput> Inputs { get; }

    /// <summary>Gets the scale of a prediction for which the caller names none.</summary>
    /// <remarks>
    /// It is <see cref="PredictionScale.Mean"/> for a Gaussian response, <see cref="PredictionScale.Probability"/> for a binomial
    /// one and <see cref="PredictionScale.ExpectedCount"/> for a Poisson one.
    /// </remarks>
    public PredictionScale DefaultScale { get; }

    /// <summary>Gets whether the predictor has the uncertainty of its coefficients, which intervals need.</summary>
    /// <remarks>It is false for a mixed fit, for a Gaussian fit without residual degrees of freedom, and after
    /// <see cref="PredictorOptions.IncludeCovariance"/> was false.</remarks>
    public bool HasCovariance => _state.Covariance is not null;

    /// <summary>Gets whether the estimated covariance of any group effects was near a rank boundary. False without groups.</summary>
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
    /// row, its effect describes that row. The file of a Gaussian fit can hold one training response and one value of each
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
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double.</exception>
    public void PredictInto(IReadOnlyDataFrame data, Span<double> destination) => PredictInto(data, destination, DefaultScale);

    /// <summary>Writes the numbers that <see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/> gives, or nothing if a row fails.</summary>
    /// <param name="data">The frame.</param>
    /// <param name="destination">One element for each row.</param>
    /// <param name="scale">The scale.</param>
    /// <exception cref="ArgumentException">The destination has the wrong length, or
    /// <see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/> would refuse the frame or the scale.</exception>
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

    private void CheckScale(PredictionScale scale)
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
            throw new ArgumentException(problem, nameof(scale));
        }
    }

    private double[] Predict(FrameColumnIndex frame, PredictionScale scale)
    {
        // Read every column before calculating any row, so that a problem with a column comes first.
        const string Parameter = "data";
        var inputs = ReadInputs(_population);
        var groups = _state.Schema.Groups.ToDictionary(group => group, group => group.MapSeries(Find(group.Name), Parameter));
        var blocks = new BlockRows[_state.Effects.Count];
        for (var b = 0; b < blocks.Length; b++)
        {
            var (group, design, _) = _state.Schema.Varying[b];
            blocks[b] = new BlockRows(design, design == _population ? inputs : ReadInputs(design), groups[group],
                _state.Effects[b], _population);
        }

        double[]? offsets = null;
        if (_state.Offset is { } offset && scale != PredictionScale.Rate)
        {
            offsets = offset.Type.ReadNumbers(offset.Name, Find(offset.Name), Parameter);
            if (_state.IsLogExposure)
            {
                Offset.TakeLogs(offset.Name, offsets, allowMissing: true, Parameter);
            }
        }

        var trials = scale == PredictionScale.ExpectedSuccesses && _state.Trials is { } column
            ? column.Type.ReadCounts(column.Name, Find(column.Name), Parameter)
            : null;
        var results = new double[frame.RowCount];
        var row = new double[_population.ColumnCount];
        for (var i = 0; i < results.Length; i++)
        {
            _population.WriteRow(i, inputs, row, null);
            var predictor = Evaluate(row);
            if (offsets is not null)
            {
                predictor += offsets[i];
            }

            foreach (var block in blocks)
            {
                predictor = block.Add(i, predictor, row, Parameter);
            }

            if (!double.IsFinite(predictor))
            {
                if (!row.Contains(double.NaN) && !(offsets is not null && double.IsNaN(offsets[i])) &&
                    !Array.Exists(blocks, block => block.HasMissing))
                {
                    throw new OverflowException($"The predictor overflowed at row {i}.");
                }

                results[i] = double.NaN;
                continue;
            }

            results[i] = Restore(predictor, scale, trials, i);
            if (double.IsInfinity(results[i]))
            {
                throw new OverflowException($"The prediction overflowed at row {i}.");
            }
        }

        return results;

        double[][] ReadInputs(DesignSchema design) =>
            [.. design.Inputs.Select(input => input.Read(Find(input.Name)))];

        IReadOnlySeries Find(string name) => !frame.TryFind(name, out var match) ? throw FrameExtensions.Missing(name, Parameter)
            : match.Second is not null ? throw FrameExtensions.Ambiguous(name, Parameter)
            : frame[match.First].Series;
    }

    // Each kind of fit adds its products in its own way, and the last bit can depend on it. See PredictMean of the fits.
    private double Evaluate(ReadOnlySpan<double> row)
    {
        if (_state.Solver is { } solver)
        {
            return row.Contains(double.NaN) ? double.NaN : solver.Predict(solver.HasIntercept ? row[1..] : row);
        }

        return _state.Effects.Count == 0 ? NumericInput.Dot(row, _state.Coefficients.Span)
            : PinnedPrimitives.Dot(row, _state.Coefficients.Span);
    }

    private double Restore(double predictor, PredictionScale scale, Counts? trials, int row)
    {
        if (scale == PredictionScale.LinearPredictor)
        {
            return predictor;
        }

        var mean = RegressionSpec.Mean(Link, predictor);
        return trials is null ? mean
            : trials.Missing[row] ? double.NaN
            : RegressionSpec.ExpectedSuccesses(mean, predictor, trials.Values[row]);
    }

    /// <summary>The rows of one varying block in one call.</summary>
    private sealed class BlockRows
    {
        private readonly DesignSchema _design;
        private readonly double[][] _inputs;
        private readonly GroupIndex _groups;
        private readonly ReadOnlyMemory<double> _effects;
        private readonly double[] _row;
        private readonly DesignInput? _shared;
        private readonly Range _sharedColumns;
        private readonly double[] _sharedRow = [];

        public BlockRows(DesignSchema design, double[][] inputs, GroupIndex groups, ReadOnlyMemory<double> effects,
            DesignSchema population)
        {
            (_design, _inputs, _groups, _effects) = (design, inputs, groups, effects);
            _row = new double[design.ColumnCount];
            if (population.Inputs.FirstOrDefault(input => input.Name == groups.Name) is { } shared)
            {
                var first = population.Term(shared.Name).ColumnIndices[0];
                _shared = shared;
                _sharedColumns = first..(first + shared.ColumnCount);
                _sharedRow = new double[shared.ColumnCount];
            }
        }

        /// <summary>Gets whether the last row had a missing value.</summary>
        public bool HasMissing => _row.Contains(double.NaN);

        /// <summary>Adds the effects of the group of one row to its predictor.</summary>
        public double Add(int index, double predictor, ReadOnlySpan<double> populationRow, string parameter)
        {
            // A group and a predictor can be one column but compare its keys in different ways. PredictMean refuses a row for
            // which they disagree, and so does this. Only the population design has categories, so no other design can disagree.
            if (_shared is not null)
            {
                _groups.ValidateRow(_shared, index, populationRow[_sharedColumns], _sharedRow, parameter);
            }

            _design.WriteRow(index, _inputs, _row, null);
            var effects = _effects.Span.Slice(_groups.Codes[index] * _row.Length, _row.Length);
            for (var j = 0; j < _row.Length; j++)
            {
                predictor += _row[j] * effects[j];
            }

            return predictor;
        }
    }
}
