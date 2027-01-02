// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Kinds;

/// <summary>The kinds of study that the app offers. This is the only place that names all of them.</summary>
public static class StudyKinds
{
    /// <summary>Every kind, in the order in which a person sees them. A new study is of the first one.</summary>
    public static ImmutableArray<StudyKind> All { get; } =
        [MeansStudy.TwoGroups, MeansStudy.Paired, MeansStudy.OneGroup, RegressionStudy.Instance];
}
