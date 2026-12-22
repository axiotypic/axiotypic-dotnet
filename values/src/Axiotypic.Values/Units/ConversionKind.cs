// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>How a unit can participate in conversions.</summary>
public enum ConversionKind
{
    /// <summary>Only conversion to the same unit is supported.</summary>
    IdentityOnly = 0,

    /// <summary>Conversion uses the ratio of two fixed scale factors.</summary>
    Linear = 1,
}
