// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>Permanent operation IDs for replayable Philox streams. Never renumber or reuse an ID.</summary>
#pragma warning disable CA1027 // The replay format selects one operation. Combining 1 and 2 would alias operation 3.
public enum RandomStreamOperation
#pragma warning restore CA1027
{
    /// <summary>No operation selected. This value cannot create a stream.</summary>
    None = 0,
    /// <summary>Bayesian model fitting.</summary>
    BayesianFit = 1,
    /// <summary>Updating a posterior.</summary>
    BayesianUpdate = 2,
    /// <summary>Moving resampled draws.</summary>
    BayesianMove = 3,
    /// <summary>Sampling a prior.</summary>
    BayesianPrior = 4,
    /// <summary>Posterior prediction.</summary>
    BayesianPredict = 5,
    /// <summary>Resampling weighted posterior draws.</summary>
    BayesianResample = 6,
    /// <summary>Prediction after a posterior update.</summary>
    BayesianUpdatePredict = 7,
    /// <summary>Sampling effects for a previously unseen group.</summary>
    BayesianNewGroup = 8,
    /// <summary>Sampling observation noise for a previously unseen group.</summary>
    BayesianNewGroupObservation = 9,
    /// <summary>Sampling conditional Gaussian process predictions.</summary>
    BayesianGaussianProcess = 10,
    /// <summary>Partitioning observations into training and validation sets.</summary>
    LearningSplit = 256,
    /// <summary>Drawing the training rows of a boosted tree. The job is the zero-based tree.</summary>
    LearningBoostingRows = 257,
    /// <summary>Drawing the columns of a boosted tree. The job is the zero-based tree.</summary>
    LearningBoostingColumns = 258,
    /// <summary>Shuffling inputs for a SHAP order and its reverse. The job is the zero-based pair.</summary>
    LearningShapPermutation = 259,
    /// <summary>Choosing model settings. The job is the zero-based trial.</summary>
    LearningCandidate = 260,
    /// <summary>Shuffling outcomes to test a model search. The job is the zero-based permutation.</summary>
    LearningOutcomePermutation = 261,
    /// <summary>Choosing the first centers of clusters. The job is the zero-based start.</summary>
    LearningClusterStart = 262,
    /// <summary>Drawing bootstrap samples. The job is the zero-based replicate.</summary>
    NumericsBootstrap = 512,
    /// <summary>Drawing the assignments of a permutation test. The job is the zero-based permutation.</summary>
    NumericsPermutation = 513,
    /// <summary>Drawing multinomial counts. The job identifies a draw or an independent group.</summary>
    NumericsMultinomial = 514,
    /// <summary>Simulating the future of a time series. The job is the zero-based path.</summary>
    NumericsForecast = 515,
    /// <summary>Simulating studies. The run is the size of the study and the job is its zero-based number.</summary>
    NumericsStudySimulation = 516,
    /// <summary>Simulating people who answer a test. The job is the zero-based person.</summary>
    NumericsItemResponses = 517,
    /// <summary>Regression block bootstrap replicates.</summary>
    RegressionBlockBootstrap = 0x424C4F4B,
    /// <summary>Fixed-effect parametric bootstrap replicates.</summary>
    RegressionParametricBootstrap = 0x42535450,
    /// <summary>Mixed-model parametric bootstrap replicates.</summary>
    RegressionMixedBootstrap = 0x4D495842,
    /// <summary>Regression pairs bootstrap replicates.</summary>
    RegressionPairsBootstrap = 0x50414952,
    /// <summary>Monte Carlo regression permutations.</summary>
    RegressionPermutation = 0x5045524D,
}
