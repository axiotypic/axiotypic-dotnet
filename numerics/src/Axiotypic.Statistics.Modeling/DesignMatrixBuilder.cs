// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Builds an immutable row-major design from snapshots of aligned predictors.</summary>
public sealed class DesignMatrixBuilder
{
    private readonly List<DesignInput> _inputs = [];
    private readonly Dictionary<string, int> _positions = new(StringComparer.Ordinal);
    private readonly List<double[]> _values = [];
    private readonly List<IReadOnlySeries?> _sources = [];
    private readonly List<(int Left, int Right)> _terms = [];
    private readonly HashSet<(int, int)> _pairs = [];
    private int? _rows;
    private bool _intercept;

    /// <summary>Starts an empty design, inferring the row count from the first input.</summary>
    public DesignMatrixBuilder()
    {
    }

    /// <summary>Specifies a positive row count, including for an intercept-only design.</summary>
    public DesignMatrixBuilder(int rowCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);
        _rows = rowCount;
    }

    /// <summary>Adds a column of ones in position zero.</summary>
    public DesignMatrixBuilder Intercept()
    {
        if (_intercept || _inputs.Any(input => input.UsesIndicators))
        {
            throw new InvalidOperationException("The intercept cannot be repeated or combined with full indicators.");
        }

        _intercept = true;
        return this;
    }

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the required parameters decide first: a name and a span, a series, or a name and a series.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    /// <summary>Copies a numeric predictor and learns any requested transformation.</summary>
    public DesignMatrixBuilder Continuous<T>(string name, ReadOnlySpan<T> values,
        Center center = default, Scale scale = default) where T : struct, INumberBase<T>
    {
        Validate(name, values.Length, nameof(values));
        var snapshot = NumericInput.Copy(name, values);
        return Add(new ContinuousInput<T>(name, snapshot, center, scale), snapshot, null);
    }

    /// <summary>Uses the name and numeric values of a series.</summary>
    public DesignMatrixBuilder Continuous<T>(IReadOnlySeries<T> series,
        Center center = default, Scale scale = default) where T : struct, INumberBase<T> =>
        AddContinuous(SeriesName(series), nameof(series), series, center, scale);

    /// <summary>Registers a numeric series under a model name.</summary>
    public DesignMatrixBuilder Continuous<T>(string name, IReadOnlySeries<T> series,
        Center center = default, Scale scale = default) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return AddContinuous(name, nameof(name), series, center, scale);
    }

    /// <summary>Copies a categorical predictor with explicit keys in coefficient order.</summary>
    public DesignMatrixBuilder Categorical<T>(string name, ReadOnlySpan<T> values, ReadOnlySpan<T> levels,
        Coding? coding = null, IEqualityComparer<T>? comparer = null) where T : notnull, IEquatable<T>
    {
        Validate(name, values.Length, nameof(values));
        var input = new CategoricalInput<T>(name, Lookup(name, levels, null, comparer), coding ?? Coding.Default);
        return Add(input, input.Snapshot(values), null);
    }

    /// <summary>Uses a series name and its declared levels, with optional explicit level order.</summary>
    public DesignMatrixBuilder Categorical<T>(IReadOnlySeries<T> series, Coding? coding = null, T[]? levels = null)
        where T : notnull, IEquatable<T> => AddCategorical(SeriesName(series), nameof(series), series, coding, levels);

    /// <summary>Registers a categorical series under a model name, preserving its membership rules.</summary>
    public DesignMatrixBuilder Categorical<T>(string name, IReadOnlySeries<T> series,
        Coding? coding = null, T[]? levels = null) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return AddCategorical(name, nameof(name), series, coding, levels);
    }
#pragma warning restore RS0026

    // A series can supply the name. An error in the name is then an error in the series.
    private DesignMatrixBuilder AddContinuous<T>(string name, string nameParameter, IReadOnlySeries<T> series, Center center,
        Scale scale) where T : struct, INumberBase<T>
    {
        Validate(name, series.Length, nameof(series), nameParameter);
        var snapshot = NumericInput.Copy(name, series);
        return Add(new ContinuousInput<T>(name, snapshot, center, scale), snapshot, series);
    }

    private DesignMatrixBuilder AddCategorical<T>(string name, string nameParameter, IReadOnlySeries<T> series, Coding? coding,
        T[]? levels) where T : notnull, IEquatable<T>
    {
        Validate(name, series.Length, nameof(series), nameParameter);
        var input = new CategoricalInput<T>(name, Levels(name, series, levels), coding ?? Coding.Default);
        return Add(input, input.Snapshot(series.AsReadOnlySpan(), nameof(series)), series);
    }

    // The feature plan transfers ownership of a private, finite column. Its fitted scaler owns any standardization.
    internal void PreparedContinuous(string name, double[] values)
    {
        Validate(name, values.Length, nameof(values));
        Add(new ContinuousInput<double>(name, values, default, default), values, null);
    }

    // The lookup can include a reserved indicator without changing the training series or its category set.
    internal void PreparedCategorical(string name, ReadOnlySpan<string> values, CategoryLookup<string> levels, Coding coding)
    {
        Validate(name, values.Length, nameof(values));
        var input = new CategoricalInput<string>(name, levels, coding);
        Add(input, input.Snapshot(values), null);
    }

    internal static CategoryLookup<T> Levels<T>(string name, IReadOnlySeries<T> series, T[]? levels)
        where T : notnull, IEquatable<T>
    {
        IReadOnlyCategorySet<T>? categories = null;
        if (series.IsCategorical)
        {
            categories = series.Categories as IReadOnlyCategorySet<T>
                ?? throw new ArgumentException($"Incompatible category metadata for '{MessageText.Describe(name)}'.",
                    nameof(series));
        }

        if (levels is null)
        {
            return categories is not null ? KeepCulture(new CategoryLookup<T>(categories, Order(categories, nameof(levels))))
                : throw new ArgumentException(
                    $"Column '{MessageText.Describe(name)}' has no declared categories. Supply explicit levels.",
                    nameof(levels));
        }

        return KeepCulture(Lookup<T>(name, levels, categories, null));
    }

    // The default comparer of text reads the current culture at each comparison. A lookup must keep the rules that it was
    // built with, even if a later caller runs under another culture.
    private static CategoryLookup<T> KeepCulture<T>(CategoryLookup<T> levels) where T : notnull, IEquatable<T>
    {
        var culture = StringComparer.CurrentCulture;
        if (levels is CategoryLookup<string> text && text.Comparers.Sort == Comparer<string>.Default)
        {
            return (CategoryLookup<T>)(object)new CategoryLookup<string>([.. text.Keys], culture);
        }

        if (levels is CategoryLookup<NaValue<string>> optional && optional.Comparers.Sort == Comparer<NaValue<string>>.Default)
        {
            return (CategoryLookup<T>)(object)new CategoryLookup<NaValue<string>>([.. optional.Keys],
                EqualityComparer<NaValue<string>>.Create((x, y) => culture.Equals(x.Value, y.Value), x => culture.GetHashCode(x.Value)));
        }

        return levels;
    }

    internal static CategoryLookup<T> Lookup<T>(string name, ReadOnlySpan<T> levels, IReadOnlyCategorySet<T>? categories,
        IEqualityComparer<T>? comparer) where T : notnull, IEquatable<T>
    {
        try
        {
            return categories is null ? new CategoryLookup<T>(levels, comparer) : new CategoryLookup<T>(categories, levels);
        }
        catch (ArgumentException e) when (e.ParamName == "keys")
        {
            // The lookup names its own parameter, and does not know the input.
            throw new ArgumentException(
                $"The levels of '{MessageText.Describe(name)}' must be present and distinct, and match any " +
                "declared categories and their order.",
                nameof(levels), e);
        }
    }

    // A repeated input in a local design uses the original snapshot and training transform.
    internal void Reuse(string name, DesignMatrixBuilder source)
    {
        var index = source._positions[name];
        Add(source._inputs[index], source._values[index], source._sources[index]);
    }

    /// <summary>Crosses two previously registered main effects. The right column varies fastest.</summary>
    public DesignMatrixBuilder Interaction(string left, string right) =>
        Interaction(Find(left), Find(right));

    /// <summary>Finds the two unambiguous registered series by reference without reading them again.</summary>
    public DesignMatrixBuilder Interaction(IReadOnlySeries left, IReadOnlySeries right) =>
        Interaction(Find(left), Find(right));

    /// <summary>Materializes the design and its training schema without retaining the original series.</summary>
    /// <exception cref="InvalidOperationException">
    /// The design has no terms or no row count, or it has no intercept and a category has no chosen coding. The second
    /// case is valid if one category uses <see cref="Coding.Indicators"/>.
    /// </exception>
    public DesignMatrix Build() => BuildSchema().Create(_rows!.Value, [.. _values]);

    internal DesignSchema BuildSchema()
    {
        // Intercept can follow Categorical, so this check has to wait until now.
        var error = Coding.FindMissingChoice(_intercept,
            _inputs.ConvertAll(input => (input.Name, input.UsesIndicators, input.UsesDefaultCoding)),
            _terms.Where(term => term.Right >= 0).Select(term => (_inputs[term.Left].Name, _inputs[term.Right].Name)));
        return error is null ? SchemaInOrder(null) : throw new InvalidOperationException(error);
    }

    // Formulas register all inputs before products, then restore the requested column order. They check the codings
    // before they read any data, so the check in Build does not run for them.
    internal DesignMatrix BuildInOrder(List<int>? order) => SchemaInOrder(order).Create(_rows!.Value, [.. _values]);

    private DesignSchema SchemaInOrder(List<int>? order)
    {
        if (_rows is null || (!_intercept && _inputs.Count == 0))
        {
            throw new InvalidOperationException("Specify at least one term and a positive row count.");
        }

        var terms = order is null ? _terms : order.ConvertAll(index => _terms[index]);
        return new DesignSchema([.. _inputs], _intercept, terms);
    }

    internal static string SeriesName(IReadOnlySeries series, [CallerArgumentExpression(nameof(series))] string? parameter = null)
    {
        ArgumentNullException.ThrowIfNull(series, parameter);
        return string.IsNullOrWhiteSpace(series.Name)
            ? throw new ArgumentException("Supply a name for an unnamed series.", parameter)
            : series.Name;
    }

    private static T[] Order<T>(IReadOnlyCategorySet<T> categories, string parameter) where T : notnull, IEquatable<T>
    {
        if (categories.IsOrdered)
        {
            return Enumerable.Range(0, categories.Count).Select(i => categories[i]).ToArray();
        }

        var keys = categories.ToArray();
        if (keys is string[] text)
        {
            Array.Sort(text, StringComparer.Ordinal);
        }
        else if (Type.GetTypeCode(typeof(T)) is >= TypeCode.SByte and <= TypeCode.UInt64
            || (typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(NaInt<>))
            || typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128)
            || typeof(T) == typeof(nint) || typeof(T) == typeof(nuint) || typeof(T) == typeof(BigInteger))
        {
            Array.Sort(keys);
        }
        else
        {
            throw new ArgumentException("Specify an explicit level order for these keys.", parameter);
        }

        return keys;
    }

    private void Validate(string name, int rows, string parameter, string nameParameter = "name")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, nameParameter);
        ArgumentOutOfRangeException.ThrowIfZero(rows, parameter);
        if (_rows.HasValue && _rows != rows)
        {
            throw new ArgumentException($"Input '{MessageText.Describe(name)}' requires {_rows} rows.", parameter);
        }

        if (_positions.ContainsKey(name))
        {
            throw new ArgumentException($"Duplicate input '{MessageText.Describe(name)}'.", nameParameter);
        }
    }

    private DesignMatrixBuilder Add(DesignInput input, double[] values, IReadOnlySeries? source)
    {
        if (input.UsesIndicators && (_intercept || _inputs.Any(other => other.UsesIndicators)))
        {
            throw new InvalidOperationException("Use one full-indicator factor and no intercept.");
        }

        _rows ??= values.Length;
        _positions.Add(input.Name, _inputs.Count);
        _terms.Add((_inputs.Count, -1));
        _inputs.Add(input);
        _values.Add(values);
        _sources.Add(source);
        return this;
    }

    private int Find(string name, [CallerArgumentExpression(nameof(name))] string? parameter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, parameter);
        return _positions.TryGetValue(name, out var index) ? index
            : throw new ArgumentException($"Unregistered input '{MessageText.Describe(name)}'.", parameter);
    }

    private int Find(IReadOnlySeries series, [CallerArgumentExpression(nameof(series))] string? parameter = null)
    {
        ArgumentNullException.ThrowIfNull(series, parameter);
        var index = _sources.FindIndex(source => ReferenceEquals(source, series));
        if (index < 0 || _sources.FindLastIndex(source => ReferenceEquals(source, series)) != index)
        {
            throw new ArgumentException("The series must be registered exactly once. Use model names to disambiguate.", parameter);
        }

        return index;
    }

    private DesignMatrixBuilder Interaction(int left, int right)
    {
        var pair = (Math.Min(left, right), Math.Max(left, right));
        if (left == right || _pairs.Contains(pair))
        {
            throw new ArgumentException("An interaction needs two distinct inputs and can occur only once.", nameof(right));
        }

        if (_inputs[left].UsesIndicators || _inputs[right].UsesIndicators)
        {
            throw new InvalidOperationException("Full-indicator interactions duplicate the other main effect.");
        }

        _pairs.Add(pair);
        _terms.Add((left, right));
        return this;
    }
}
