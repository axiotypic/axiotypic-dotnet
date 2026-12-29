// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling.Formulas;

namespace Axiotypic.Statistics.Modeling;

// A declaration knows how to register its native element type with the existing builder.
// Named declarations resolve a frame at Bind. Direct declarations read their series at On.
internal sealed class Predictor
{
    private readonly Type _type;
    private readonly IReadOnlySeries? _source;
    private readonly Center _center;
    private readonly Scale _scale;
    private readonly Coding? _coding;
    private readonly Array? _levels;
    private readonly Action<DesignMatrixBuilder, IReadOnlyDataFrame?> _register;
    private readonly Func<PlanInput> _describe;
    private readonly Func<bool> _lacksLevels;

    private Predictor(string name, Type type, IReadOnlySeries? source,
        Action<DesignMatrixBuilder, IReadOnlyDataFrame?> register, Func<PlanInput> describe,
        Center center = default, Scale scale = default, Coding? coding = null, Array? levels = null,
        Func<bool>? lacksLevels = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        _type = type;
        _source = source;
        _register = register;
        _describe = describe;
        _center = center;
        _scale = scale == Scale.By(1) ? default : scale;
        _coding = coding;
        _levels = levels;
        _lacksLevels = lacksLevels ?? (() => false);
    }

    internal string Name { get; }
    internal bool IsContinuous => _coding is null;
    internal bool UsesIndicators => _coding?.Kind == CodingKind.Indicators;
    internal bool UsesDefaultCoding => _coding is { IsDefault: true };
    internal bool LacksLevels => _lacksLevels();

    internal static Predictor Continuous<T>(string name, IReadOnlySeries<T>? series, Center center, Scale scale)
        where T : struct, INumberBase<T> =>
        new(name, typeof(T), series,
            (builder, frame) => builder.Continuous(name, series ?? frame!.RequireUniqueSeries<T>(name), center, scale),
            () => new PlanNumber<T>(name, SavedNumberType.Of<T>(name), center, scale), center, scale);

    internal static Predictor Categorical<T>(string name, IReadOnlySeries<T>? series, Coding? coding, T[]? levels)
        where T : notnull, IEquatable<T>
    {
        var keys = levels?.ToArray();
        return new Predictor(name, typeof(T), series,
            (builder, frame) => builder.Categorical(name, series ?? frame!.RequireUniqueSeries<T>(name), coding, keys),
            () => PlanCategory<T>.Create(name, coding ?? Coding.Default, keys),
            coding: coding ?? Coding.Default, levels: keys, lacksLevels: TooFewLevels);

        // Treatment and sum coding need two levels. The levels in a frame are not known yet.
        bool TooFewLevels() => keys is not null ? keys.Length < 2
            : series is not null && !(series.IsCategorical && series.Categories is IReadOnlyCategorySet<T> { Count: >= 2 });
    }

    internal PlanInput Describe() => _describe();

    internal void Register(DesignMatrixBuilder builder, IReadOnlyDataFrame? frame) => _register(builder, frame);

    internal bool Matches(Grouping group) => group.Uses(_type, _source);

    internal bool Matches(Predictor other) =>
        _type == other._type && ReferenceEquals(_source, other._source)
        && _center == other._center && _scale == other._scale
        && _coding?.Kind == other._coding?.Kind && Equals(_coding?.Reference, other._coding?.Reference)
        && Grouping.SameLevels(_levels, other._levels);
}

internal sealed record VaryingTerm(FormulaPlan Plan, Grouping Group, Covariance Covariance);

internal readonly record struct FormulaTerm(Predictor? Left, Predictor? Right = null, VaryingTerm? Block = null)
{
    internal static FormulaTerm Varying(FormulaTerm[] terms, Grouping group, Covariance covariance)
    {
        if (!Enum.IsDefined(covariance))
        {
            throw new ArgumentOutOfRangeException(nameof(covariance));
        }

        if (terms.Length == 0 || terms.Any(t => t.Block is not null || t.Right is not null || t.Left is { IsContinuous: false }))
        {
            throw new ArgumentException("A varying block needs an intercept or continuous main effects.", nameof(terms));
        }

        return new FormulaTerm(null, Block: new(new FormulaPlan(terms), group, covariance));
    }
}

// Normalize once, after all additions. A product may precede one or both of its main effects.
internal sealed class FormulaPlan
{
    private readonly List<Predictor> _inputs = [];
    private readonly List<(string Left, string Right)> _interactions = [];
    private readonly List<int> _order = [];
    private readonly bool _intercept;
    private readonly List<VaryingTerm> _blocks = [];

    internal FormulaPlan(FormulaTerm[] terms, string? response = null, string? offset = null, string? trials = null)
    {
        if (offset is not null && (offset == response || offset == trials))
        {
            throw new ArgumentException($"Duplicate input '{MessageText.Describe(offset)}'.", nameof(offset));
        }

        var sources = new Dictionary<string, Predictor>(StringComparer.Ordinal);
        var mains = new HashSet<string>(StringComparer.Ordinal);
        var pairs = new HashSet<(string, string)>();
        var productPositions = new List<int>();
        foreach (var term in terms)
        {
            if (term.Block is { } block)
            {
                foreach (var input in block.Plan._inputs)
                {
                    Check(input);
                }

                AddBlock(block);
                continue;
            }

            if (term.Left is not { } left)
            {
                _intercept = true;
                continue;
            }

            Check(left);
            if (term.Right is not { } right)
            {
                if (mains.Add(left.Name))
                {
                    _order.Add(_inputs.Count);
                    _inputs.Add(left);
                }

                continue;
            }

            Check(right);
            if (left.Name == right.Name)
            {
                throw new ArgumentException("An interaction needs two distinct predictors.", nameof(terms));
            }

            if (!pairs.Contains((right.Name, left.Name)) && pairs.Add((left.Name, right.Name)))
            {
                // The builder registers products after all inputs. Remember their formula positions.
                productPositions.Add(_order.Count);
                _order.Add(_interactions.Count);
                _interactions.Add((left.Name, right.Name));
            }
        }

        // A predictor can follow its grouping or appear only in a later block.
        foreach (var block in _blocks)
        {
            if (sources.TryGetValue(block.Group.Name, out var predictor) && !predictor.Matches(block.Group))
            {
                throw new ArgumentException($"Conflicting declarations for '{MessageText.Describe(block.Group.Name)}'.",
                    nameof(terms));
            }
        }

        if (!_intercept && _inputs.Count == 0)
        {
            throw new ArgumentException("Include at least one population term.", nameof(terms));
        }

        if (_inputs.Count(input => input.UsesIndicators) > (_intercept ? 0 : 1))
        {
            throw new ArgumentException("Use one full-indicator factor and no intercept.", nameof(terms));
        }

        foreach (var (left, right) in _interactions)
        {
            if (sources[left].UsesIndicators || sources[right].UsesIndicators)
            {
                throw new ArgumentException("Full-indicator interactions duplicate the other main effect.", nameof(terms));
            }

            if (!mains.Contains(left) || !mains.Contains(right))
            {
                throw new ArgumentException(
                    $"Include both main effects for '{MessageText.Describe(left)}:{MessageText.Describe(right)}'.",
                    nameof(terms));
            }
        }

        // If a declaration already shows too few levels, let the builder report that. Until it is corrected, no change to
        // the intercept or to another category's coding gives a valid model.
        if (!_inputs.Any(input => input.LacksLevels) && Coding.FindMissingChoice(_intercept,
            _inputs.ConvertAll(input => (input.Name, input.UsesIndicators, input.UsesDefaultCoding)), _interactions,
            _blocks.Any(block => block.Plan._intercept)) is { } error)
        {
            throw new ArgumentException(error, nameof(terms));
        }

        foreach (var position in productPositions)
        {
            _order[position] += _inputs.Count;
        }

        void Check(Predictor input)
        {
            if (input.Name == response || input.Name == offset || input.Name == trials)
            {
                throw new ArgumentException($"Duplicate input '{MessageText.Describe(input.Name)}'.", nameof(terms));
            }

            if (!sources.TryAdd(input.Name, input) && !input.Matches(sources[input.Name]))
            {
                throw new ArgumentException($"Conflicting declarations for '{MessageText.Describe(input.Name)}'.",
                    nameof(terms));
            }
        }

        void AddBlock(VaryingTerm block)
        {
            var name = block.Group.Name;
            if (name == response || name == offset || name == trials)
            {
                throw new ArgumentException($"Duplicate input '{MessageText.Describe(name)}'.", nameof(terms));
            }

            var local = block.Plan;
            foreach (var existing in _blocks.Where(b => b.Group.Name == name))
            {
                if (!existing.Group.Matches(block.Group))
                {
                    throw new ArgumentException($"Conflicting groups for '{MessageText.Describe(name)}'.",
                        nameof(terms));
                }

                var other = existing.Plan;
                if (other._intercept == local._intercept && existing.Covariance == block.Covariance &&
                    other._inputs.Select(x => x.Name).SequenceEqual(local._inputs.Select(x => x.Name)))
                {
                    return;
                }

                if ((other._intercept && local._intercept) ||
                    other._inputs.Any(input => local._inputs.Any(x => x.Name == input.Name)))
                {
                    throw new ArgumentException($"Overlapping varying terms for '{MessageText.Describe(name)}'.",
                        nameof(terms));
                }
            }

            _blocks.Add(block);
        }
    }

    /// <summary>Binds terms that hold their own series.</summary>
    internal static RegressionSpec Bind(SeriesTerms terms, Response response, Link link, Offset? offset)
    {
        var plan = new FormulaPlan(terms.Terms, response.Name, offset?.Name, (response as BinomialResponse)?.TrialsName);
        return plan.Bind(null, response, link, offset);
    }

    internal RegressionSpec Bind(IReadOnlyDataFrame? frame, Response response, Link link, Offset? offset)
    {
        var snapshots = new Dictionary<string, DesignMatrixBuilder>(StringComparer.Ordinal);
        var design = Build(frame, response.Count, snapshots);
        var spec = new RegressionSpec(design, response, link, offset);
        var groups = new Dictionary<string, GroupIndex>(StringComparer.Ordinal);
        foreach (var block in _blocks)
        {
            if (!groups.TryGetValue(block.Group.Name, out var index))
            {
                index = block.Group.Bind(frame);
                groups.Add(block.Group.Name, index);
            }

            var local = block.Plan.Build(frame, response.Count, snapshots);
            spec = spec.WithVarying(index, local, block.Covariance);
        }

        return spec;
    }

    /// <summary>Describes the population terms in the order of the design. A formula over series has no use for this.</summary>
    internal PlanFormula Describe(BinomialColumns response)
    {
        if (_blocks.Count != 0)
        {
            throw new NotSupportedException("A plan cannot hold a formula with effects that vary by group.");
        }

        var terms = _order.ConvertAll(position => position < _inputs.Count
            ? new PlanTerm(_inputs[position].Name)
            : new PlanTerm(_interactions[position - _inputs.Count].Left, _interactions[position - _inputs.Count].Right));
        return new PlanFormula(response, _intercept, [.. _inputs.Select(input => input.Describe())], [.. terms]);
    }

    private DesignMatrix Build(IReadOnlyDataFrame? frame, int rows, Dictionary<string, DesignMatrixBuilder> snapshots)
    {
        var builder = new DesignMatrixBuilder(rows);
        if (_intercept)
        {
            builder.Intercept();
        }

        foreach (var input in _inputs)
        {
            if (snapshots.TryGetValue(input.Name, out var source))
            {
                builder.Reuse(input.Name, source);
            }
            else
            {
                input.Register(builder, frame);
                snapshots.Add(input.Name, builder);
            }
        }

        foreach (var (left, right) in _interactions)
        {
            builder.Interaction(left, right);
        }

        return builder.BuildInOrder(_order);
    }
}
