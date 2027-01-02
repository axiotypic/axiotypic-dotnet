// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>How a series of repairs ended.</summary>
public enum RepairOutcome
{
    /// <summary>A fit passed every check, and it covers the draws of every earlier fit.</summary>
    Passed,
    /// <summary>No fit passed, and no allowed change was left that suits the warnings. The model itself may need a change.</summary>
    NoChangeLeft,
    /// <summary>No fit passed before the policy's limit on the number of fits or on the work.</summary>
    LimitReached,
    /// <summary>A fit passed every check, but an earlier fit had draws in a region that this one never reached.</summary>
    RegionMissed,
}
