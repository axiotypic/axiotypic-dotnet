// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>How a Savitzky–Golay filter handles the ends of a signal.</summary>
public enum SavitzkyGolayMode
{
    /// <summary>Fit a polynomial to each end window and evaluate it at the end samples.</summary>
    Interpolate,

    /// <summary>Reflect about the end samples without repeating them.</summary>
    Mirror,

    /// <summary>Repeat the nearest end sample.</summary>
    Nearest,

    /// <summary>Continue periodically from the opposite end.</summary>
    Wrap,

    /// <summary>Pad with the supplied constant, zero by default.</summary>
    Constant,
}
