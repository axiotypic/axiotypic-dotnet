// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Kinds;

/// <summary>The names of the analyses.</summary>
internal static class AnalysisNames
{
    /// <summary>The names, in the order of <see cref="AnalysisKind"/>.</summary>
    public static ImmutableArray<string> All { get; } = ["p-value", "Posterior probability"];
}
