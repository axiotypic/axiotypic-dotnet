// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Charts;

/// <summary>What a color stands for. The same thing has the same color in every chart and tile.</summary>
public enum ChartColor
{
    /// <summary>Something to compare with, such as no gain.</summary>
    Muted,

    /// <summary>The gain is exactly the one that is expected.</summary>
    Power,

    /// <summary>The gain is uncertain.</summary>
    Success,

    /// <summary>How precise the estimate is. The gain does not matter.</summary>
    Precision,
}
