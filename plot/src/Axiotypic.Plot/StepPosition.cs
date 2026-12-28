// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Where a step line changes height between observations, in increasing x order.</summary>
public enum StepPosition
{
    /// <summary>Change at the first x, then hold the next height.</summary>
    Start,

    /// <summary>Hold the first height, then change at the next x.</summary>
    End,
}
