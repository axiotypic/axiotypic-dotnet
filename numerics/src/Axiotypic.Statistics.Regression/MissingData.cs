// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The specification has missing inputs, so no model was fitted.</summary>
/// <param name="Observations">One entry per missing input. A row with two missing inputs can appear twice.</param>
public sealed record MissingData(IReadOnlyList<MissingObservation> Observations);
