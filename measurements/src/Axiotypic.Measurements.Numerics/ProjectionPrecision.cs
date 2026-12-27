// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements.Numerics;

/// <summary>Whether the output uses the original representation.</summary>
public enum ProjectionPrecision
{
    /// <summary>Every present value retains its stored representation.</summary>
    Exact,
    /// <summary>The caller requested conversion to binary floating point, even if all values happen to fit.</summary>
    Approximate,
}
