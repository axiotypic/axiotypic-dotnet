// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>A consecutive run of coordinates in a flat parameter vector, in declaration order.</summary>
/// <param name="Length">Number of coordinates, which must be positive.</param>
/// <param name="Frozen">Keep these coordinates fixed and exclude their gradients from clipping.</param>
public readonly record struct ParameterBlock(int Length, bool Frozen = false);
