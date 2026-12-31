// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>An expression to evaluate in every draw, with a name for messages.</summary>
internal readonly record struct PosteriorRoot(string Name, Expr Values);

/// <summary>Collects the numbers of a <see cref="RegressionPredictor"/> from the draws of one regression.</summary>
internal sealed class PosteriorExport
{
    private readonly ParameterDraws _draws;
    private readonly RegressionParts _parts;
    private readonly DrawTable _coefficients;
    private readonly DrawTable? _residualScales;
    private readonly DrawTable[] _effects;
    private readonly DrawTable[] _factors;
    private readonly List<(PosteriorRoot Root, DrawTable Table, int Start, int Step)> _targets = [];

    public PosteriorExport(ParameterDraws draws, RegressionParts parts)
    {
        (_draws, _parts) = (draws, parts);
        var count = checked(draws.Chains * draws.Draws);
        Kept = draws.Importance is { } importance
            ? [.. Enumerable.Range(0, count).Where(i => importance.Normalized[i] > 0)]
            : [.. Enumerable.Range(0, count)];
        _coefficients = new DrawTable(Kept.Length, parts.Coefficients.Values.Length);
        Add("coefficients", parts.Coefficients.Values, _coefficients);
        if (parts.StandardDeviation is { } deviation)
        {
            _residualScales = new DrawTable(Kept.Length, 1);
            Add("standard deviation", deviation, _residualScales);
        }

        _effects = new DrawTable[parts.Varying.Count];
        _factors = new DrawTable[parts.Varying.Count];
        for (var b = 0; b < parts.Varying.Count; b++)
        {
            var effect = parts.Varying[b];
            var q = effect.Effects.Count;
            _effects[b] = new DrawTable(Kept.Length, checked(effect.Block.Groups.Count * q));
            _factors[b] = new DrawTable(Kept.Length, PredictorPosterior.TriangleLength(q));
            for (var i = 0; i < q; i++)
            {
                Add($"effects of '{effect.Block.Groups.Name}'", effect.Effects[i], _effects[b], i, q);
                for (var j = 0; j <= i; j++)
                {
                    // A diagonal covariance keeps the zeros of the new table.
                    if (effect.Factor(i, j) is { } entry)
                    {
                        Add($"scales of '{effect.Block.Groups.Name}'", entry, _factors[b], PredictorPosterior.TriangleLength(i) + j);
                    }
                }
            }
        }

        Roots = [.. _targets.Select(target => target.Root)];

        void Add(string name, Expr values, DrawTable table, int start = 0, int step = 1) =>
            _targets.Add((new PosteriorRoot(name, values), table, start, step));
    }

    /// <summary>Gets the positions of the draws with a weight above zero, one chain after another.</summary>
    public int[] Kept { get; }

    public PosteriorRoot[] Roots { get; }

    /// <summary>Refuses the draws and the parts of a response that a predictor cannot hold.</summary>
    public static void CheckSupport(ParameterDraws draws, RegressionParts parts)
    {
        if (parts.StandardDeviation is { Length: not 1 })
        {
            throw new NotSupportedException("The Gaussian standard deviation can differ between rows. A predictor has one standard " +
                "deviation for all rows, and cannot know those of new rows.");
        }

        if (parts.AdditionalPredictor is not null)
        {
            throw new NotSupportedException("The response has an additional predictor. A predictor cannot calculate its value for new " +
                "rows. Put its terms in the design, or predict with the model.");
        }

        if (draws.Import is not null)
        {
            throw new NotSupportedException("The draws are imported from another program. Their file does not say which variables are " +
                "the coefficients.");
        }

        if (draws is PriorDraws)
        {
            throw new NotSupportedException("The draws come from the prior. A predictor needs draws from a fit.");
        }

        if (draws.Sampler is null)
        {
            throw new NotSupportedException("The draws began as draws from the prior, so there is no record of a sampler for the " +
                "predictor to keep. Fit the model instead.");
        }
    }

    /// <summary>Gets everything except the draws. The model knows the name and type of each column.</summary>
    public static PredictorState Describe(RegressionParts parts, PredictorOptions options)
    {
        if (options.ResponseName is { } response)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(response, nameof(options));
        }

        if (options.OffsetColumn is not null && parts.TrainingOffset is null)
        {
            throw new ArgumentException("The model has no offset, so it has no use for an offset column.", nameof(options));
        }

        if (options.TrialsColumn is not null && parts.Link != Link.Logit)
        {
            throw new ArgumentException("Only a binomial model has trials.", nameof(options));
        }

        var state = new PredictorState
        {
            Schema = parts.Schema,
            Link = parts.Link,
            ResponseName = options.ResponseName ?? KnownName(parts.Response),
            Offset = FindColumn(nameof(PredictorOptions.OffsetColumn), options.OffsetColumn, parts.TrainingOffset?.Name,
                parts.TrainingOffset?.ItemType),
            IsLogExposure = parts.Offset == OffsetKind.LogExposure,
            Trials = FindColumn(nameof(PredictorOptions.TrialsColumn), options.TrialsColumn, parts.Trials, parts.TrialsType),
            Label = options.Label is { IsEmpty: false } label ? label : null,
            LibraryVersion = RunEnvironment.Current.LibraryVersion,
        };
        if (parts.TrainingOffset is not null && state.Offset is null)
        {
            throw new ArgumentException("The offset of the model has no name. Give its column in " +
                $"{nameof(PredictorOptions)}.{nameof(PredictorOptions.OffsetColumn)}.", nameof(options));
        }

        foreach (var input in state.ListInputs())
        {
            // A design and a group accept more types than a frame does, so no frame could ever have such a column.
            if (!Series.TryGetDataType(input.ItemType, out _))
            {
                throw new NotSupportedException($"The input '{MessageText.Describe(input.Name)}' has the type {input.ItemType.Name}, " +
                    "which a data frame cannot hold. Fit the model with a column of another type.");
            }
        }

        return state.FindRepeatedName() is { } repeated
            ? throw new ArgumentException($"Duplicate input '{MessageText.Describe(repeated)}'.", nameof(options))
            : state;

        PredictorColumn? FindColumn(string option, ColumnRef? given, string? name, Type? type)
        {
            if (given is not null)
            {
                return new PredictorColumn(given.Name, SavedNumberType.Find(given.ItemType) ??
                    throw new ArgumentException($"{option} needs a numeric type, and not {given.ItemType.Name}.", nameof(options)));
            }

            return KnownName(name) is null || type is null ? null
                : new PredictorColumn(name!, SavedNumberType.Find(type) ??
                    throw new NotSupportedException($"The input '{MessageText.Describe(name)}' has the type {type.Name}, which a " +
                        $"predictor cannot read. Give a column of another type in {nameof(PredictorOptions)}.{option}."));
        }
    }

    /// <summary>Stores the values of one root in one kept draw.</summary>
    public void Store(int draw, int root, ReadOnlySpan<double> values)
    {
        var (_, table, start, step) = _targets[root];
        // Reloaded draws can meet a model with another formula, which can give a value that no fit could.
        if (table == _residualScales && !(values[0] > 0))
        {
            var (chain, position) = Math.DivRem(Kept[draw], _draws.Draws);
            throw new ArithmeticException($"The standard deviation is not positive at chain {chain}, draw {position}. Declare the " +
                "same model as the fit.");
        }

        var row = table.Row(draw);
        for (var i = 0; i < values.Length; i++)
        {
            row[start + (i * step)] = values[i];
        }
    }

    /// <summary>Makes the posterior after <see cref="Store"/> has every value.</summary>
    public PredictorPosterior Build(bool useDoublePrecision, bool isModelProved, CancellationToken cancellationToken)
    {
        // The next step can give up the double values, so calculate the diagnostics first.
        var checks = CheckSampling(isModelProved, cancellationToken);
        return new PredictorPosterior
        {
            DrawCount = Kept.Length,
            UseDoublePrecision = useDoublePrecision,
            Coefficients = Convert(_coefficients),
            ResidualScales = _residualScales is null ? null : Convert(_residualScales),
            Effects = Array.ConvertAll(_effects, Convert),
            Factors = Array.ConvertAll(_factors, Convert),
            Weights = FindWeights(),
            Checks = checks,
        };

        // A conditional expression would turn null into empty memory, which is not the same.
        ReadOnlyMemory<double>? FindWeights()
        {
            if (_draws.Importance is not { } importance)
            {
                return null;
            }

            var weights = Array.ConvertAll(Kept, i => importance.Normalized[i]);
            return Array.TrueForAll(weights, weight => weight == weights[0]) ? (ReadOnlyMemory<double>?)null : weights;
        }

        PredictorNumbers Convert(DrawTable table) => PredictorNumbers.Create(table.Values, useDoublePrecision);
    }

    /// <summary>Finds the worst diagnostic of any number that the predictor holds. A constant number has none.</summary>
    private PosteriorChecks CheckSampling(bool isModelProved, CancellationToken cancellationToken)
    {
        var worst = RankDiagnostics.Undefined;
        // These are the rules of ElementSummary. Weighted draws have no rank diagnostics. Draws that were selected within
        // chains have only R-hat.
        var hasSteps = _draws.Order == RowOrder.Steps;
        if (_draws.Importance is null && (hasSteps || (_draws.Order == RowOrder.SelectedWithinChains && _draws.Chains > 1)))
        {
            var cancellation = new SummaryCancellation(cancellationToken);
            var workspace = new RankWorkspace(_draws.Chains, _draws.Draws);
            var values = workspace.Values;
            foreach (var table in (IEnumerable<DrawTable>)[_coefficients, .. _residualScales is null ? [] : new[] { _residualScales },
                .. _effects, .. _factors])
            {
                for (var column = 0; column < table.Columns; column++)
                {
                    cancellation.Check();
                    table.CopyColumn(column, values);
                    var chains = new ReadOnlyTensorSpan<double>(values, [_draws.Chains, _draws.Draws]);
                    var ranks = hasSteps ? ChainDiagnostics.EvaluateRanks(chains, workspace, cancellation)
                        : worst with { RankNormalizedRHat = ChainDiagnostics.RankNormalizedRHat(chains, cancellation) };
                    worst = new RankDiagnostics(double.MaxNumber(worst.RankNormalizedRHat, ranks.RankNormalizedRHat),
                        double.MinNumber(worst.BulkEffectiveSampleSize, ranks.BulkEffectiveSampleSize),
                        double.MinNumber(worst.TailEffectiveSampleSize, ranks.TailEffectiveSampleSize));
                }
            }
        }

        return new PosteriorChecks(_draws.Sampler!.Divergences, Known(worst.RankNormalizedRHat),
            Known(worst.BulkEffectiveSampleSize), Known(worst.TailEffectiveSampleSize), isModelProved);

        static double? Known(double value) => double.IsNaN(value) ? null : value;
    }

    // A series can have a blank name, which a file does not accept.
    private static string? KnownName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name;

    /// <summary>One row of numbers for each kept draw.</summary>
    private sealed class DrawTable(int draws, int columns)
    {
        public int Columns => columns;
        public double[] Values { get; } = new double[checked(draws * columns)];
        public Span<double> Row(int draw) => Values.AsSpan(draw * columns, columns);

        public void CopyColumn(int column, Span<double> destination)
        {
            for (var draw = 0; draw < draws; draw++)
            {
                destination[draw] = Values[(draw * columns) + column];
            }
        }
    }
}
