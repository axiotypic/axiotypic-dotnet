// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Csv;

/// <summary>CSV settings. Fields use double quotes, a one-character delimiter and strict UTF-8.</summary>
public sealed record CsvOptions
{
    private ImmutableDictionary<string, (Type Type, ImmutableArray<string> Tokens)> Missing { get; init; }
        = ImmutableDictionary.Create<string, (Type, ImmutableArray<string>)>(StringComparer.Ordinal);

    /// <summary>Gets comma-separated, invariant text with no implicit missing tokens.</summary>
    public static CsvOptions Invariant { get; } = new();

    /// <summary>Gets the separator between fields. The default is a comma.</summary>
    public char Delimiter { get; init; } = ',';

    /// <summary>Gets the culture for numbers. Date and time fields use ISO formats.</summary>
    public CultureInfo Culture { get; init; } = CultureInfo.InvariantCulture;

    /// <summary>Gets the column, row, field length and diagnostic limits and the optional source label.</summary>
    public FrameImportOptions Limits { get; init; } = new();

    /// <summary>Gets the maximum encoded bytes, including header, quoting and line endings. Defaults to one GiB.</summary>
    public long MaxBytes { get; init; } = 1L << 30;

    /// <summary>Returns a copy with this column's exact missing tokens. The first is used on output. No tokens clears the rule.</summary>
    public CsvOptions WithMissingTokens(ColumnRef column, params string[] tokens)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(tokens);
        foreach (string token in tokens)
        {
            ArgumentNullException.ThrowIfNull(token, nameof(tokens));
        }

        return this with
        {
            Missing = tokens.Length == 0
                ? Missing.Remove(column.Name)
                : Missing.SetItem(column.Name, (column.ItemType, tokens.ToImmutableArray())),
        };
    }

    internal ImmutableArray<string> Tokens(string name) =>
        Missing.TryGetValue(name, out var rule) ? rule.Tokens : [];

    internal static bool IsMissing(ReadOnlySpan<char> text, ImmutableArray<string> tokens)
    {
        foreach (string token in tokens)
        {
            if (text.SequenceEqual(token))
            {
                return true;
            }
        }

        return false;
    }

    internal CsvOptions Validate(FrameSchema? schema)
    {
        ArgumentNullException.ThrowIfNull(Culture);
        ArgumentNullException.ThrowIfNull(Limits);
        ArgumentOutOfRangeException.ThrowIfNegative(MaxBytes);
        if (Delimiter is '"' or '\r' or '\n' or '\0' or '\uFEFF' || char.IsSurrogate(Delimiter))
        {
            throw new ArgumentException("The delimiter must be a single character other than quote, newline, NUL or BOM.");
        }

        Limits.Validate(schema?.Fields.Count ?? 1);
        foreach (var (name, rule) in Missing)
        {
            if (schema is not null &&
                (!schema.TryGetPosition(name, out var position) || schema.Fields[position].ItemType != rule.Type))
            {
                throw new ArgumentException(
                    $"Missing tokens refer to an unknown or mistyped column '{MessageText.Describe(name)}'.",
                    nameof(schema));
            }

            if (rule.Tokens.Any(t => t.Length > Limits.MaxFieldLength))
            {
                throw new ArgumentException(
                    $"A missing token for '{MessageText.Describe(name)}' exceeds the field length limit.");
            }
        }

        return this with { Culture = CultureInfo.ReadOnly((CultureInfo)Culture.Clone()) };
    }
}
