// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.GaussianProcesses;

// The log density of n responses y with mean zero and covariance matrix A. It is the log normalization,
// −(log(det A) + n log(2π)) / 2, less half the quadratic form yᵀA⁻¹y. With a trend, y holds
// responses minus their prior means. For A = LLᵀ, solve Lz = y to see why the quadratic
// measures distance from the mean. It is zᵀz, the sum of squares after removing the correlations
// and scaling to unit variance. For a single response this reduces to y² divided by its variance.
internal readonly record struct LikelihoodTerms(double LogDensity, double LogNormalization, double HalfQuadratic);
