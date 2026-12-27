// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.SignalProcessing;

/// <summary>How to evaluate a linear convolution or correlation.</summary>
public enum ConvolutionMethod
{
    /// <summary>Choose a method based on the number of products and padded transform length.</summary>
    Auto,

    /// <summary>Compute the overlapping dot products directly.</summary>
    Direct,

    /// <summary>Multiply zero-padded Fourier transforms and apply the inverse transform.</summary>
    Fft,
}
