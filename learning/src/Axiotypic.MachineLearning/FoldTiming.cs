// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Elapsed times for one fit and the predictions on its test rows, excluding scoring.</summary>
public sealed class FoldTiming
{
    internal FoldTiming(TimeSpan fit, TimeSpan prediction)
    {
        Fit = fit;
        Prediction = prediction;
    }

    /// <summary>Gets the time spent fitting the plan, including its transforms.</summary>
    public TimeSpan Fit { get; }

    /// <summary>Gets the time to select the test rows and predict them.</summary>
    public TimeSpan Prediction { get; }
}
