// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One statistic of a dataset, evaluated on the observation scale.</summary>
public delegate double DataStatistic(ReadOnlySpan<double> values);
