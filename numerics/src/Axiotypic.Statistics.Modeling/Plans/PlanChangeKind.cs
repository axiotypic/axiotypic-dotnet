// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>When the plan of a replication was changed. Nothing checks this choice.</summary>
public enum PlanChangeKind
{
    /// <summary>The change was decided before anyone saw an outcome of the new study.</summary>
    PlannedAmendment,

    /// <summary>The change was decided after someone saw an outcome of the new study, or nobody can say when it was.</summary>
    ExploratoryAnalysis,
}
