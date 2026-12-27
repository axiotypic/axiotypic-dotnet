// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.SignalProcessing;

/// <summary>Which part of the full linear convolution or correlation to return.</summary>
public enum ConvolutionMode
{
    /// <summary>All n + m − 1 samples, with zero extension at the boundaries.</summary>
    Full,

    /// <summary>Return n samples, dropping floor((m − 1)/2) from the start of the full result.</summary>
    Same,

    /// <summary>Only samples where the shorter input lies entirely inside the longer one.</summary>
    Valid,
}
