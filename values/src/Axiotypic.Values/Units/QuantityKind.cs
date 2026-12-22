// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>The property expressed by a quantity. Only units of the same kind can be converted.</summary>
public enum QuantityKind
{
    /// <summary>No kind has been specified. This is invalid for unit lookup.</summary>
    Unspecified = 0,

    /// <summary>Elapsed time.</summary>
    Duration = 1,

    /// <summary>Distance or extent.</summary>
    Length = 2,

    /// <summary>Mass.</summary>
    Mass = 3,

    /// <summary>A number of items.</summary>
    Count = 4,

    /// <summary>A dimensionless ratio, including percentages.</summary>
    Fraction = 5,

    /// <summary>A temperature reading.</summary>
    Temperature = 6,
}
