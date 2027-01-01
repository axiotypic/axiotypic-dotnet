// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace StudyDesigner.Core.Causal;

/// <summary>An arrow in the drawing.</summary>
/// <param name="From">The cause.</param>
/// <param name="To">What it affects.</param>
/// <param name="Kind">What it does for the question.</param>
/// <param name="IsNew">Whether it is not part of the graph yet.</param>
/// <param name="Start">Where the line starts.</param>
/// <param name="End">Where the line ends, inside the head.</param>
/// <param name="Head">The corners of the head. The first one is the tip.</param>
/// <param name="Width">The width of the line.</param>
/// <param name="Label">The effect, or an empty text for a new arrow.</param>
/// <param name="LabelBounds">The box of the effect.</param>
public sealed record DrawnArrow(int From, int To, ArrowKind Kind, bool IsNew, PointD Start, PointD End, ImmutableArray<PointD> Head,
    double Width, string Label, RectD LabelBounds);
