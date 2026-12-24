// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>A named training transformation, independent of the observations used to learn it.</summary>
public abstract class DesignInput
{
    private protected DesignInput(string name, Type type, int width)
    {
        Name = name;
        ItemType = type;
        ColumnCount = width;
    }

    /// <summary>Gets the ordinal, case-sensitive frame name.</summary>
    public string Name { get; }
    /// <summary>Gets the required element type of the prediction series.</summary>
    public Type ItemType { get; }
    /// <summary>Gets the number of main-effect columns.</summary>
    public int ColumnCount { get; }

    internal abstract TermKind TermKind { get; }
    internal abstract double[] Read(IReadOnlySeries data);
    internal abstract double ReadGroupKey(GroupIndex groups, int row);

    /// <summary>Writes every main-effect column for one value. A missing value gives NaN in each.</summary>
    /// <returns>False if a column overflows.</returns>
    internal abstract bool TryEncode(double value, Span<double> columns);
    internal virtual string Label(int column) => Name;
    internal virtual bool UsesIndicators => false;
    internal virtual bool UsesDefaultCoding => false;
    internal virtual bool SameTransform(DesignInput other) => ReferenceEquals(this, other);
    internal abstract void CheckSaved();
    internal abstract void Write(Utf8JsonWriter writer);
}

/// <summary>A numeric input with the center and divisor fixed at training time.</summary>
public sealed class ContinuousInput<T> : DesignInput where T : struct, INumberBase<T>
{
    internal ContinuousInput(string name, double[] values, Center center, Scale scale)
        : base(name, typeof(T), 1)
    {
        Center = center.Learn ? SpanPrimitives.Mean<double>(values) : center.Value;
        if (!double.IsFinite(Center))
        {
            throw new ArgumentException($"The center for '{name}' must be finite.", nameof(center));
        }

        if (scale.Learn && values.Length < 2)
        {
            throw new ArgumentException("Sample scaling needs at least two observations.", nameof(scale));
        }

        Divisor = scale.Learn ? SpanPrimitives.StandardDeviation<double>(values)
            : scale.Value == 0 ? 1 : scale.Value;
        if (!double.IsFinite(Divisor) || Divisor <= 0)
        {
            throw new ArgumentException($"The divisor for '{name}' must be finite and positive.", nameof(scale));
        }
    }

    /// <summary>Gets the subtracted training value.</summary>
    public double Center { get; }
    /// <summary>Gets the positive divisor.</summary>
    public double Divisor { get; }

    internal override TermKind TermKind => TermKind.Continuous;
    internal override double ReadGroupKey(GroupIndex groups, int row) => double.CreateChecked(groups.KeyAt<T>(row));
    internal override bool SameTransform(DesignInput other) =>
        other is ContinuousInput<T> numeric && Center == numeric.Center && Divisor == numeric.Divisor;
    internal override double[] Read(IReadOnlySeries data) =>
        NumericInput.Copy(Name, data.RequireType<T>(Name, nameof(data)));
    internal override void CheckSaved() => _ = SavedNumberType.Of<T>(Name);
    internal override void Write(Utf8JsonWriter writer) => SavedNumberType.Of<T>(Name).Write(writer, this);

    internal override bool TryEncode(double value, Span<double> columns)
    {
        var difference = value - Center;
        var result = double.IsInfinity(difference) ? (value / Divisor) - (Center / Divisor) : difference / Divisor;
        columns[0] = result;
        return !double.IsInfinity(result);
    }
}

/// <summary>A factor that retains the original level keys and membership rules.</summary>
public sealed class CategoricalInput<T> : DesignInput where T : notnull, IEquatable<T>
{
    internal CategoricalInput(string name, CategoryLookup<T> levels, Coding coding)
        : base(name, typeof(T), levels.Keys.Count - (coding.Kind == CodingKind.Indicators ? 0 : 1))
    {
        if (ColumnCount <= 0)
        {
            throw new ArgumentException($"The coding for '{name}' requires more levels.", nameof(levels));
        }

        Levels = levels;
        Kind = coding.Kind;
        UsesDefaultCoding = coding.IsDefault;
        if (Kind == CodingKind.Treatment)
        {
            ReferenceIndex = coding.Reference is null ? 0
                : coding.Reference is T key ? levels.IndexOf(key) : -1;
            if (ReferenceIndex < 0)
            {
                throw new ArgumentException($"Unknown reference level for '{name}'.", nameof(coding));
            }
        }
    }

    /// <summary>Gets the training keys and their zero-based positions.</summary>
    public CategoryLookup<T> Levels { get; }
    /// <summary>Gets the coding used for all rows.</summary>
    public CodingKind Kind { get; }
    /// <summary>Gets the treatment reference position, or null for other codings.</summary>
    public int? ReferenceIndex { get; }

    internal override TermKind TermKind => TermKind.Categorical;
    internal override bool UsesIndicators => Kind == CodingKind.Indicators;
    internal override bool UsesDefaultCoding { get; }

    internal override double[] Read(IReadOnlySeries data) =>
        Snapshot(data.RequireType<T>(Name, nameof(data)).AsReadOnlySpan());

    internal override double ReadGroupKey(GroupIndex groups, int row)
    {
        var index = Levels.IndexOf(groups.KeyAt<T>(row));
        return index >= 0 ? index : throw new ArgumentException($"Unknown level of '{Name}' at row {row}.");
    }

    internal override void CheckSaved() => SavedKeyType.Check(Name, Levels);
    internal override void Write(Utf8JsonWriter writer) => SavedKeyType.Of<T>(Name).Write(writer, this);

    internal double[] Snapshot(ReadOnlySpan<T> values)
    {
        var result = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            if (CategorySet.IsMissing(values[i]))
            {
                result[i] = double.NaN;
                continue;
            }

            var position = Levels.IndexOf(values[i]);
            if (position < 0)
            {
                throw new ArgumentException($"Unknown level of '{Name}' at row {i}.", nameof(values));
            }

            result[i] = position;
        }

        return result;
    }

    private int Level(int column) => column >= ReferenceIndex ? column + 1 : column;

    internal override string Label(int column) => $"{Name}[{Levels.Keys[Level(column)]}]";

    internal override bool TryEncode(double value, Span<double> columns)
    {
        if (double.IsNaN(value))
        {
            columns.Fill(double.NaN);
            return true;
        }

        // Only sum coding has a level after its last column and no reference.
        var level = (int)value;
        if (Kind == CodingKind.Sum && level == columns.Length)
        {
            columns.Fill(-1);
            return true;
        }

        columns.Clear();
        if (level != ReferenceIndex)
        {
            columns[level > ReferenceIndex ? level - 1 : level] = 1;
        }

        return true;
    }
}

/// <summary>Resolves typed model inputs without choosing an arbitrary duplicate name.</summary>
public static class FrameExtensions
{
    /// <summary>Finds one ordinal name match before checking its type.</summary>
    public static IReadOnlySeries<T> RequireUniqueSeries<T>(this IReadOnlyDataFrame frame, string name)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        IReadOnlySeries? match = null;
        for (var i = 0; i < frame.Count; i++)
        {
            var series = frame[i];
            if (string.Equals(series.Name, name, StringComparison.Ordinal))
            {
                match = match is null ? series : throw Ambiguous(name, nameof(frame));
            }
        }

        return (match ?? throw Missing(name, nameof(frame))).RequireType<T>(name, nameof(frame));
    }

    internal static IReadOnlySeries<T> RequireType<T>(this IReadOnlySeries series, string name, string parameter)
        where T : IEquatable<T> =>
        series as IReadOnlySeries<T> ?? throw new ArgumentException($"Input '{name}' requires {typeof(T).Name} values.", parameter);

    internal static ArgumentException Ambiguous(string name, string parameter) => new($"Ambiguous input '{name}'.", parameter);

    internal static ArgumentException Missing(string name, string parameter) => new($"Missing input '{name}'.", parameter);
}
