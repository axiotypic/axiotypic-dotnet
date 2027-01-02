// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace StudyDesigner.Core;

/// <summary>
/// How a kind of study tests a gain. It is a record, so that two studies with the same design are equal and a planner can keep its
/// results.
/// </summary>
internal abstract record TTestDesign
{
    /// <summary>Creates the test.</summary>
    /// <param name="standardDeviation">The standard deviation of the scores or the changes.</param>
    /// <param name="alternative">The direction of the test.</param>
    /// <param name="level">The significance level.</param>
    public abstract StudyTest CreateTest(double standardDeviation, AlternativeHypothesis alternative, double level);
}
