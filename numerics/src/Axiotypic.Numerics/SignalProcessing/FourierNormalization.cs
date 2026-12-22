// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.SignalProcessing;

/// <summary>Scaling of a Fourier transform of length n, following the NumPy and SciPy conventions.</summary>
public enum FourierNormalization
{
    /// <summary>Leave the forward transform unscaled and divide the inverse by n.</summary>
    Backward,

    /// <summary>Divide the forward transform by n and leave the inverse unscaled.</summary>
    Forward,

    /// <summary>Divide both transforms by the square root of n to preserve energy.</summary>
    Ortho,
}
