// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says how a test calculates its p-value.</summary>
/// <remarks>
/// An exact p-value counts the ways to rearrange the observations, so it suits samples of any size, but the count takes
/// longer as the samples grow. An approximation is quick, and can be poor for small samples. Each test documents its
/// approximation and the sizes at which it changes from one to the other.
/// </remarks>
public enum PValueMethod
{
    /// <summary>An exact p-value for samples up to a size that the test documents, and an approximation above it.</summary>
    Automatic = 0,

    /// <summary>An exact p-value, however long it takes.</summary>
    Exact = 1,

    /// <summary>An approximation for large samples, whatever the size.</summary>
    Approximate = 2,
}
