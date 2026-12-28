// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The range of one numeric input near a profile, and the value of the profile.</summary>
public sealed class ObservedRange
{
    internal ObservedRange(string column, double value, double minimum, double maximum) =>
        (Column, Value, Minimum, Maximum) = (column, value, minimum, maximum);

    /// <summary>Gets the input.</summary>
    public string Column { get; }

    /// <summary>Gets the value in the profile.</summary>
    public double Value { get; }

    /// <summary>Gets the smallest value in the rows.</summary>
    public double Minimum { get; }

    /// <summary>Gets the largest value in the rows.</summary>
    public double Maximum { get; }

    /// <summary>Gets whether the value lies in the range. Both ends count.</summary>
    public bool IsObserved => Value >= Minimum && Value <= Maximum;
}
