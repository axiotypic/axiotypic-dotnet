// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>An sRGB color with straight alpha: the color channels are not multiplied by the alpha.</summary>
/// <remarks>
/// The four bytes are in this order in memory. In C#, <c>default(Rgba32)</c> is <see cref="Colors.Transparent"/>.
/// </remarks>
/// <param name="R">The amount of red.</param>
/// <param name="G">The amount of green.</param>
/// <param name="B">The amount of blue.</param>
/// <param name="A">The opacity. Zero is invisible and 255 hides whatever is behind.</param>
public readonly record struct Rgba32(byte R, byte G, byte B, byte A);
