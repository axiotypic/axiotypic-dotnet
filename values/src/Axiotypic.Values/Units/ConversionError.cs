// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>The outcome of an exact unit conversion.</summary>
public enum ConversionError
{
    /// <summary>The conversion succeeded.</summary>
    None = 0,

    /// <summary>The units express different kinds of quantities.</summary>
    WrongKind = 1,

    /// <summary>The units have the same kind but no supported transformation.</summary>
    UnsupportedConversion = 2,

    /// <summary>The result is in range but cannot be represented exactly as a decimal.</summary>
    Inexact = 3,

    /// <summary>The magnitude exceeds the range of a decimal.</summary>
    Overflow = 4,
}
