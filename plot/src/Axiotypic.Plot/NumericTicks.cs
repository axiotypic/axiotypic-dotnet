// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Plot;

/// <summary>All requested positions, including those outside the range of a particular figure.</summary>
internal sealed record NumericTicks(ImmutableArray<(ExactNumber Value, string Label)> Entries, bool Literal)
{
    public static NumericTicks Create<T>(T[] values, string[]? labels)
        where T : INumber<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        if (labels is not null && labels.Length != values.Length)
        {
            throw new ArgumentException("Give each tick one label.", nameof(labels));
        }

        var reader = NumberReader.Find<T>() ?? throw new ArgumentException("Use a supported numeric type for ticks.", nameof(values));
        var entries = ImmutableArray.CreateBuilder<(ExactNumber Value, string Label)>(values.Length);
        var seen = labels is null ? null : new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < values.Length; i++)
        {
            var value = values[i];
            if (CategorySet.IsMissing(value) || !reader.IsFinite(value))
            {
                throw new ArgumentException("Each tick needs a finite value.", nameof(values));
            }

            var exact = reader.ToExact(value);
            if (i > 0 && exact.CompareTo(entries[i - 1].Value) <= 0)
            {
                throw new ArgumentException("Give tick values in strictly increasing order.", nameof(values));
            }

            string label;
            if (labels is null)
            {
                // A binary float's exact fraction can take hundreds of digits. Use the original type's round-trip text.
                label = reader.IsBinaryFloat && !exact.IsZero ? value.ToString(null, CultureInfo.InvariantCulture) : exact.ToString();
            }
            else
            {
                label = labels[i];
                if (string.IsNullOrWhiteSpace(label) || !seen!.Add(label))
                {
                    throw new ArgumentException("Give each tick a distinct, nonblank label.", nameof(labels));
                }
            }

            entries.Add((exact, label));
        }

        return new(entries.MoveToImmutable(), labels is { Length: > 0 });
    }

    public bool Equals(NumericTicks? other) =>
        other is not null && Literal == other.Literal && Entries.AsSpan().SequenceEqual(other.Entries.AsSpan());

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Literal);
        foreach (var entry in Entries)
        {
            hash.Add(entry);
        }

        return hash.ToHashCode();
    }

    /// <summary>Project only after sharing, padding and margins have settled the limits.</summary>
    public ImmutableArray<Tick> Project(PreparedDomain domain, ScaleKind kind)
    {
        var ticks = ImmutableArray.CreateBuilder<Tick>();
        var width = domain.End - domain.Start;
        var nonlinear = kind is ScaleKind.Log10 or ScaleKind.SquareRoot ? new NonlinearScale(domain, kind) : null;
        foreach (var (value, label) in Entries)
        {
            if (value.CompareTo(domain.Start) >= 0 && value.CompareTo(domain.End) <= 0)
            {
                var fraction = nonlinear?.Share(value) ?? value.ToShare(domain.Start, width);
                ticks.Add(new(value, fraction, label));
            }
        }

        return ticks.DrainToImmutable();
    }
}
