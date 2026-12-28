// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>The limits of an axis or of a line, in the caller's own number type.</summary>
internal abstract record Domain
{
    /// <summary>Gets the type of the limits.</summary>
    public abstract Type ValueType { get; }

    /// <summary>Checks a range and keeps its exact limits.</summary>
    /// <exception cref="ArgumentException">The range is empty, or a limit is infinite.</exception>
    public static Domain<T> Create<T>(Range<T> range, string parameter)
        where T : INumber<T>, IMinMaxValue<T>
    {
        if (range.IsEmpty)
        {
            throw new ArgumentException("The domain is empty. Give it a start and an end.", parameter);
        }

        return T.IsFinite(range.Start) && T.IsFinite(range.End)
            ? new(range)
            : throw new ArgumentException("The domain needs a finite start and a finite end.", parameter);
    }

    /// <summary>Returns the limits without rounding, or null for a type that a linear axis cannot place.</summary>
    public abstract PreparedDomain? ToExact();

    /// <summary>Prepares a fitted line that starts and ends at these limits.</summary>
    public abstract PreparedLayer PrepareFittedLine(Layer layer, FittedLineData data, PanelPreparation panel);
}

/// <inheritdoc cref="Domain"/>
internal sealed record Domain<T>(Range<T> Range) : Domain
    where T : INumber<T>, IMinMaxValue<T>
{
    public override Type ValueType => typeof(T);

    public override PreparedDomain? ToExact()
    {
        return NumberReader.Find<T>() is { } reader
            ? new(reader.ToExact(Range.Start), reader.ToExact(Range.End))
            {
                StartFromDouble = reader.IsBinaryFloat,
                EndFromDouble = reader.IsBinaryFloat,
            }
            : null;
    }

    public override PreparedLayer PrepareFittedLine(Layer layer, FittedLineData data, PanelPreparation panel)
    {
        return panel.PrepareFittedLine(layer, data, Column.Share([Range.Start, Range.End]));
    }
}
