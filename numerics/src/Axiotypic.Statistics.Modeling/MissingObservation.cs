// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>A missing source value, identified before applying the training transformations.</summary>
public readonly record struct MissingObservation(string Input, int Row);
