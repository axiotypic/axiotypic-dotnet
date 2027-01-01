// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>Who takes part in a study, and how a gain shows up.</summary>
public enum StudyDesign
{
    /// <summary>Two groups of different people. The gain is the difference between their means.</summary>
    TwoGroups,

    /// <summary>The same people before and after. The gain is the mean of their changes.</summary>
    Paired,

    /// <summary>One group, compared with a fixed value. The gain is the distance of its mean from that value.</summary>
    OneGroup,

    /// <summary>
    /// One group in which the cause varies, analyzed with a regression that a causal graph chose. The gain is what one standard
    /// deviation more of the cause adds to the outcome.
    /// </summary>
    Regression,
}
