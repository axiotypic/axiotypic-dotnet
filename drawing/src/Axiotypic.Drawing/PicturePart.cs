// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>A run of steps in a picture that a caller gave a name.</summary>
/// <param name="Name">The name. Several parts can have the same one.</param>
/// <param name="Start">The index of the first step.</param>
/// <param name="Count">The number of steps, which is zero for a part that paints nothing.</param>
/// <param name="Ink">A rectangle around the marks, or no value if there are none.</param>
/// <param name="Depth">How many parts of the same picture this one is inside.</param>
internal readonly record struct PicturePart(string Name, int Start, int Count, RectD? Ink, int Depth);
