// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>A score on a specified number of rows, including an explanation if it is undefined.</summary>
public sealed class ScoreValue
{
    internal ScoreValue(double value, int sampleCount, string? undefinedReason)
    {
        Value = value;
        SampleCount = sampleCount;
        UndefinedReason = undefinedReason;
    }

    /// <summary>Gets the metric value, or NaN if it is undefined.</summary>
    public double Value { get; }

    /// <summary>Gets the number of rows supplied to the metric.</summary>
    public int SampleCount { get; }

    /// <summary>Gets the reason the value is undefined, or null for a defined value.</summary>
    public string? UndefinedReason { get; }
}
