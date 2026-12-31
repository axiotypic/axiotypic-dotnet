// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Names the rule that a <see cref="FittedNumericFeature"/> applies after it fills missing values.</summary>
public enum NumericScaling
{
    /// <summary>Keeps the filled values in their original units.</summary>
    None,

    /// <summary>Subtracts the mean and divides by the population standard deviation.</summary>
    Standardize,

    /// <summary>Subtracts the minimum and divides by the distance from the minimum to the maximum.</summary>
    Range,

    /// <summary>Subtracts the median and divides by the distance between the quartiles.</summary>
    InterquartileRange,
}
