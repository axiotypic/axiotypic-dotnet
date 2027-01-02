// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>The kinds of study in the cases that other versions of the app read too.</summary>
#pragma warning disable CA1515 // Theories take it as a parameter, and xUnit needs them to be public.
public enum StudyDesign
#pragma warning restore CA1515
{
    /// <summary>Two groups of different people.</summary>
    TwoGroups,

    /// <summary>The same people before and after.</summary>
    Paired,

    /// <summary>One group, compared with a fixed value.</summary>
    OneGroup,

    /// <summary>A regression that a causal graph chose.</summary>
    Regression,
}
