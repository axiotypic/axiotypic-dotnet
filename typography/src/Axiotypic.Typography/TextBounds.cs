// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>
/// The edges of what a text paints, in the units of the page. They count from the start of the baseline, with y pointing
/// down, so <paramref name="Top"/> is negative for ink above the baseline.
/// </summary>
/// <param name="Left">The left edge. It is negative for ink that starts before the first pen position.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Right">The right edge. It can lie beyond the last pen position.</param>
/// <param name="Bottom">The bottom edge.</param>
public readonly record struct TextBounds(double Left, double Top, double Right, double Bottom);
