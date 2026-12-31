// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>One shuttle launch. Trouble is 1 if hot gas eroded or passed at least one O-ring, and 0 if not.</summary>
public sealed record Flight(string Launch, int Temperature, int Trouble);
