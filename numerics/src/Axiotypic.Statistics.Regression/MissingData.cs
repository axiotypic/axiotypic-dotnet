// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The specification has missing inputs, so no model was fitted.</summary>
/// <param name="Observations">The missing inputs, by name and row.</param>
public sealed record MissingData(IReadOnlyList<MissingObservation> Observations);
