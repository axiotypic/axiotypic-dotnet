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
/// <para>
/// The comparison with <c>PredictMean</c> holds within one process, also after a save and a load. In another process,
/// the last digits can depend on the processor, which of its instructions .NET uses, the operating system and the
/// version of .NET.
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
    /// <exception cref="InvalidOperationException">The terms of a row of a Gaussian model with groups almost cancel, with its offset or
    /// with each other, and a coefficient does not have enough digits for what is left.</exception>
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
    /// <exception cref="InvalidOperationException">The terms of a row of a Gaussian model with groups almost cancel, with its offset or
    /// with each other, and a coefficient does not have enough digits for what is left.</exception>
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
    /// <exception cref="InvalidOperationException">The terms of a row of a Gaussian model with groups almost cancel, with its offset or
    /// with each other, and a coefficient does not have enough digits for what is left.</exception>
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double.</exception>
    public void PredictInto(IReadOnlyDataFrame data, Span<double> destination) => PredictInto(data, destination, DefaultScale);

    /// <summary>Writes the numbers that <see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/> gives, or nothing if a row fails.</summary>
    /// <param name="data">The frame.</param>
    /// <param name="destination">One element for each row.</param>
    /// <param name="scale">The scale.</param>
    /// <exception cref="ArgumentException">The destination has the wrong length, or
    /// <see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/> would refuse the frame or the scale.</exception>
    /// <exception cref="InvalidOperationException">The terms of a row of a Gaussian model with groups almost cancel, with its offset or
    /// with each other, and a coefficient does not have enough digits for what is left.</exception>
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
        var groups = _state.Schema.Groups.ToDictionary(group => group.Name,
            group => group.MapSeries(Find(group.Name, group.KeyType), Parameter), StringComparer.Ordinal);
        var blocks = new BlockRows[_state.Effects.Count];
        for (var b = 0; b < blocks.Length; b++)
        {
            var (group, design, _) = _state.Schema.Varying[b];
            blocks[b] = new BlockRows(design, design == _population ? inputs : ReadInputs(design), groups[group.Name],
                _state.Effects[b]);
        }

        double[]? offsets = null;
        if (_state.Offset is { } offset && scale != PredictionScale.Rate)
        {
            offsets = offset.Type.ReadNumbers(offset.Name, Find(offset.Name, offset.Type.ItemType), Parameter);
            if (_state.IsLogExposure)
            {
                Offset.TakeLogs(offset.Name, offsets, allowMissing: true, Parameter);
            }
        }

        var trials = scale == PredictionScale.ExpectedSuccesses && _state.Trials is { } column
            ? column.Type.ReadCounts(column.Name, Find(column.Name, column.Type.ItemType), Parameter)
            : null;
        var results = new double[frame.RowCount];
        var row = new double[_population.ColumnCount];
        var sharedColumns = FindSharedColumns(groups, [(_population, row), .. blocks.Select(block => (block.Design, block.Row))]);
        var residualScale = _state is { Effects.Count: > 0, ResidualScale: { } deviation } ? deviation : double.PositiveInfinity;
        for (var i = 0; i < results.Length; i++)
        {
            _population.WriteRow(i, inputs, row, null);
            var predictor = Evaluate(row, offsets?[i]);
            var loses = offsets is not null && RegressionSpec.LosesDigits(row, _state.Coefficients.Span, predictor, residualScale);
            foreach (var block in blocks)
            {
                predictor = block.Add(i, predictor);
            }

            foreach (var shared in sharedColumns)
            {
                shared.Check(i, Parameter);
            }

            if (!double.IsFinite(predictor))
            {
                if (!row.Contains(double.NaN) && !(offsets is not null && double.IsNaN(offsets[i])) &&
                    trials?.Missing[i] != true && !Array.Exists(blocks, block => block.HasMissing))
                {
                    throw new OverflowException($"The predictor overflowed at row {i}.");
                }

                results[i] = double.NaN;
                continue;
            }

            if (loses)
            {
                throw RegressionSpec.LostDigits(i);
            }

            results[i] = Restore(predictor, scale, trials, i);
            if (double.IsInfinity(results[i]))
            {
                throw new OverflowException($"The prediction overflowed at row {i}.");
            }
        }

        return results;

        double[][] ReadInputs(DesignSchema design) =>
            [.. design.Inputs.Select(input => input.Read(Find(input.Name, input.ItemType)))];

        IReadOnlySeries Find(string name, Type itemType)
        {
            var series = !frame.TryFind(name, out var match) ? throw FrameExtensions.Missing(name, Parameter)
                : match.Second is not null ? throw FrameExtensions.Ambiguous(name, Parameter)
                : frame[match.First].Series;
            series.CheckValues(name, itemType, Parameter);
            return series;
        }
    }

    /// <summary>Finds each design that has a predictor with the name of a group.</summary>
    private static List<SharedColumn> FindSharedColumns(Dictionary<string, GroupIndex> groups, (DesignSchema Schema, double[] Row)[] designs)
    {
        var found = new List<SharedColumn>();
        foreach (var (schema, row) in designs.DistinctBy(design => design.Schema))
        {
            foreach (var input in schema.Inputs)
            {
                if (groups.TryGetValue(input.Name, out var group))
                {
                    found.Add(new SharedColumn(group, input, row.AsMemory(schema.Term(input.Name).ColumnIndices[0], input.ColumnCount)));
                }
            }
        }

        return found;
    }

    // Each kind of fit adds its products in its own way, and the last bit can depend on it. See PredictMean of the fits.
    private double Evaluate(ReadOnlySpan<double> row, double? offset)
    {
        if (_state.Solver is { } solver)
        {
            if (row.Contains(double.NaN))
            {
                return double.NaN;
            }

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
        return trials is null ? mean
            : trials.Missing[row] ? double.NaN
            : RegressionSpec.ExpectedSuccesses(mean, predictor, trials.Values[row]);
    }

    /// <summary>The rows of one varying block in one call.</summary>
    private sealed class BlockRows(DesignSchema design, double[][] inputs, GroupIndex groups, ReadOnlyMemory<double> effects)
    {
        public DesignSchema Design => design;

        /// <summary>Gets the columns of the last row.</summary>
        public double[] Row { get; } = new double[design.ColumnCount];

        /// <summary>Gets whether the last row had a missing value.</summary>
        public bool HasMissing => Row.Contains(double.NaN);

        /// <summary>Adds the effects of the group of one row to its predictor.</summary>
        public double Add(int index, double predictor)
        {
            design.WriteRow(index, inputs, Row, null);
            var values = effects.Span.Slice(groups.Codes[index] * Row.Length, Row.Length);
            for (var j = 0; j < Row.Length; j++)
            {
                predictor += Row[j] * values[j];
            }

            return predictor;
        }
    }

    /// <summary>A column that is both a group and a predictor of one design.</summary>
    /// <remarks>
    /// The two can compare values in different ways. For example, a group can ignore the sign of its keys while a slope uses it.
    /// The fits refuse a row for which the key that they find is not the value of the predictor, and so does this.
    /// </remarks>
    private sealed class SharedColumn(GroupIndex groups, DesignInput input, ReadOnlyMemory<double> columns)
    {
        private readonly double[] _expected = new double[columns.Length];

        /// <summary>Checks the row that the design holds now.</summary>
        public void Check(int row, string parameter) => groups.ValidateRow(input, row, columns.Span, _expected, parameter);
    }
}
