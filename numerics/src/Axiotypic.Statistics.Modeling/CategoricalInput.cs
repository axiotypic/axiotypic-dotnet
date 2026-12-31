// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A factor that retains the original level keys and membership rules.</summary>
/// <remarks>
/// The keys are the possible values, such as red, green and blue. Their order and the coding
/// determine the columns. Prediction reuses these keys, including any declared level that had
/// no training rows. A new key outside this set is an error.
/// </remarks>
public sealed class CategoricalInput<T> : DesignInput where T : notnull, IEquatable<T>
{
    internal CategoricalInput(string name, CategoryLookup<T> levels, Coding coding)
        : base(name, typeof(T), levels.Keys.Count - (coding.Kind == CodingKind.Indicators ? 0 : 1))
    {
        if (ColumnCount <= 0)
        {
            throw new ArgumentException($"The coding for '{MessageText.Describe(name)}' requires more levels.",
                nameof(levels));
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
                throw new ArgumentException($"Unknown reference level for '{MessageText.Describe(name)}'.",
                    nameof(coding));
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
        Snapshot(FrameSeries<T>.Values(data.RequireType<T>(Name, nameof(data)), nameof(data)), nameof(data));

    internal override double ReadGroupKey(GroupIndex groups, int row, string parameter)
    {
        var index = Levels.IndexOf(groups.KeyAt<T>(row, parameter));
        return index >= 0 ? index : throw new ArgumentException(
            $"Unknown level of '{MessageText.Describe(Name)}' at row {row}.", parameter);
    }

    internal override void CheckSaved() => SavedKeyType.Check(Name, Levels);
    internal override void Write(Utf8JsonWriter writer) => SavedKeyType.Of<T>(Name).Write(writer, this);

    internal double[] Snapshot(ReadOnlySpan<T> values, [CallerArgumentExpression(nameof(values))] string? parameter = null)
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
                throw new ArgumentException($"Unknown level of '{MessageText.Describe(Name)}' at row {i}.", parameter);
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
