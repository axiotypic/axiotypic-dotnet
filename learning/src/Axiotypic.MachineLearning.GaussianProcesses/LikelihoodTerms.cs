// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.GaussianProcesses;

// The log density of n responses y with mean zero and covariance matrix A. It is the log normalization,
// -(log|A| + n log 2π) / 2, less half the quadratic form yᵀA⁻¹y.
internal readonly record struct LikelihoodTerms(double LogDensity, double LogNormalization, double HalfQuadratic);
