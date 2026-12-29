// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What became of one method in a run.</summary>
public enum MethodStatus
{
    /// <summary>Nobody recorded an outcome before the run was finished.</summary>
    NotAttempted,

    /// <summary>The method gave an estimate for each of its estimands.</summary>
    Succeeded,

    /// <summary>The method started and gave no estimates.</summary>
    Failed,

    /// <summary>A rule stopped the method before it started.</summary>
    Blocked,

    /// <summary>The caller stopped the method, and it gave no estimates.</summary>
    Canceled,
}
