// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>A part of a text, counted in UTF-16 units.</summary>
/// <param name="Start">The position of the first unit.</param>
/// <param name="Length">The number of units.</param>
public readonly record struct TextRange(int Start, int Length);
