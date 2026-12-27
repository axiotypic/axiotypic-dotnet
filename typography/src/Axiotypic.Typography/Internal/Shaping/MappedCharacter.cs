// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>
/// One character to shape, and the original characters that it came from.
/// </summary>
/// <param name="Scalar">The Unicode scalar value.</param>
/// <param name="Cluster">
/// The start of its cluster in the original text. Characters that share a cluster stay together, as a letter and its
/// marks do.
/// </param>
/// <param name="Source">
/// The smallest range that holds the characters that it came from. A mark that moved keeps its original place. When a
/// letter joins with a mark that is not next to it, the range also holds the marks between them.
/// </param>
internal readonly record struct MappedCharacter(uint Scalar, int Cluster, SourceRange Source)
{
    public uint Variant { get; init; }
}
