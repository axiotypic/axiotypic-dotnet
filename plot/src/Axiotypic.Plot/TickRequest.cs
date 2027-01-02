// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.DataFrames;

namespace Axiotypic.Plot;

/// <summary>All requested positions, including those outside the range of a particular figure.</summary>
internal sealed record TickRequest(ImmutableArray<(ExactNumber Value, string? Label)> Entries, bool Literal, bool IsUtc)
{
    /// <summary>Gets whether these are minor ticks. Their text appears only in messages, so it does not count in a comparison.</summary>
    public bool IsMinor { get; init; }

    public static TickRequest Create<T>(T[] values, string[]? labels, bool utc)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        if (labels is not null && labels.Length != values.Length)
        {
            throw new ArgumentException("Give each tick one label.", nameof(labels));
        }

        var reader = utc ? null : NumberReader.Find<T>();
        if (utc && !UtcInstant.Supports<T>())
        {
            throw new ArgumentException("Use a DateTimeOffset, UTC DateTime or DateTime64 for each tick.", nameof(values));
        }

        if (!utc && reader is null)
        {
            throw new ArgumentException("Use a supported numeric type for ticks.", nameof(values));
        }

        var entries = ImmutableArray.CreateBuilder<(ExactNumber Value, string? Label)>(values.Length);
        var seen = labels is null ? null : new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < values.Length; i++)
        {
            var value = values[i];
            if (reader is not null && (CategorySet.IsMissing(value) || !reader.IsFinite(value)))
            {
                throw new ArgumentException("Each tick needs a finite value.", nameof(values));
            }

            // Compare instants only after removing the offsets. Never resolve a wall time in the host time zone.
            var exact = reader is null
                ? ExactNumber.FromInteger(UtcInstant.Ticks(value, nameof(values)))
                : reader.ToExact(value);
            if (i > 0 && exact.CompareTo(entries[i - 1].Value) <= 0)
            {
                throw new ArgumentException(utc
                    ? "Give tick instants in strictly increasing UTC order."
                    : "Give tick values in strictly increasing order.", nameof(values));
            }

            // Calendar labels depend on the visible dates and the layout culture.
            string? label = null;
            if (labels is not null)
            {
                label = labels[i];
                if (string.IsNullOrWhiteSpace(label) || !seen!.Add(label))
                {
                    throw new ArgumentException("Give each tick a distinct, nonblank label.", nameof(labels));
                }
            }
            else if (reader is not null)
            {
                // A binary float's exact fraction can take hundreds of digits. Use the original type's round-trip text.
                label = reader.IsBinaryFloat && !exact.IsZero
                    ? string.Create(CultureInfo.InvariantCulture, $"{value}")
                    : exact.ToString();
            }

            entries.Add((exact, label));
        }

        return new(entries.MoveToImmutable(), labels is { Length: > 0 }, utc);
    }

    /// <summary>Finds a number that both requests place, and returns this request's text for it, or null if there is none.</summary>
    public string? FindShared(TickRequest other, PreparationCancellation cancellation)
    {
        if (IsUtc != other.IsUtc)
        {
            return null;
        }

        var positions = new HashSet<ExactNumber>(other.Entries.Length);
        foreach (var (value, _) in other.Entries)
        {
            cancellation.Check();
            positions.Add(value);
        }

        foreach (var (value, label) in Entries)
        {
            cancellation.Check();
            if (positions.Contains(value))
            {
                return label;
            }
        }

        return null;
    }

    public bool Equals(TickRequest? other)
    {
        return other is not null && IsUtc == other.IsUtc && Literal == other.Literal && IsMinor == other.IsMinor
            && (IsMinor
                ? Entries.Select(entry => entry.Value).SequenceEqual(other.Entries.Select(entry => entry.Value))
                : Entries.AsSpan().SequenceEqual(other.Entries.AsSpan()));
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(IsUtc);
        hash.Add(Literal);
        hash.Add(IsMinor);
        foreach (var (value, label) in Entries)
        {
            hash.Add(value);
            hash.Add(IsMinor ? null : label);
        }

        return hash.ToHashCode();
    }

    /// <summary>Project only after sharing, padding and margins have settled the limits.</summary>
    public ImmutableArray<TickPosition> Project(PreparedDomain domain, ScaleKind kind, PreparationCancellation cancellation)
    {
        var ticks = ImmutableArray.CreateBuilder<TickPosition>();
        var width = domain.End - domain.Start;
        var nonlinear = kind is ScaleKind.Log10 or ScaleKind.SquareRoot ? new NonlinearScale(domain, kind) : null;
        foreach (var (value, label) in Entries)
        {
            cancellation.Check();
            if (value.CompareTo(domain.Start) >= 0 && value.CompareTo(domain.End) <= 0)
            {
                var fraction = nonlinear?.Share(value) ?? value.ToShare(domain.Start, width);
                ticks.Add(new(value, fraction, label));
            }
        }

        return ticks.DrainToImmutable();
    }
}

/// <summary>A projected tick. A null label asks layout to format the UTC instant.</summary>
internal readonly record struct TickPosition(ExactNumber Value, double Fraction, string? Label);
