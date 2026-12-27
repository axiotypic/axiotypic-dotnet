// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements.Numerics;

/// <summary>An excluded source row. Its original record can carry a more specific missing reason.</summary>
public readonly record struct ProjectionExclusion(int SourceIndex, ExclusionReason Reason);
