// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>What a predictor uses a column for. A column can be both a predictor and a group.</summary>
[Flags]
public enum PredictorInputRoles
{
    /// <summary>No use. No input has this value.</summary>
    None = 0,
    /// <summary>A number or a category that the model has coefficients for.</summary>
    Predictor = 1,
    /// <summary>The key of a group, such as a school, that has its own deviations.</summary>
    Group = 2,
    /// <summary>A number that is added to the linear predictor.</summary>
    Offset = 4,
    /// <summary>A positive exposure, such as a time at risk, whose log is added to the linear predictor.</summary>
    Exposure = 8,
    /// <summary>The number of binomial trials. Only <see cref="PredictionScale.ExpectedSuccesses"/> reads this column.</summary>
    Trials = 16,
}
