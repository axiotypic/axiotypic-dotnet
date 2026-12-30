// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>How far one simulated study got.</summary>
public enum StudyStatus
{
    /// <summary>The run was canceled before the study started.</summary>
    NotStarted = 0,
    /// <summary>The analysis returned a result.</summary>
    Completed = 1,
    /// <summary>Making the data or analyzing them threw an exception.</summary>
    Failed = 2,
    /// <summary>The study started, but the run was canceled before the analysis returned.</summary>
    Canceled = 3,
}
