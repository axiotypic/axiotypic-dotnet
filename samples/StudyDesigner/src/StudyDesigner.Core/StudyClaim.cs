// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>What a significant result can say.</summary>
public enum StudyClaim
{
    /// <summary>Only a gain counts. The test is one-sided.</summary>
    GainOnly,

    /// <summary>A gain or a loss counts. The test is two-sided.</summary>
    GainOrLoss,
}
