// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>A point as a font stores it. One that is not on the curve is a control point.</summary>
internal readonly record struct Point(double X, double Y, bool IsOnCurve);
