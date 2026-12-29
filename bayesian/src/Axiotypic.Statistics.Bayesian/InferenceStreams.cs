// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

// Keep the inference names local and the replay IDs in the shared registry.
internal static class InferenceOperation
{
    internal const RandomStreamOperation Fit = RandomStreamOperation.BayesianFit;
    internal const RandomStreamOperation Update = RandomStreamOperation.BayesianUpdate;
    internal const RandomStreamOperation Move = RandomStreamOperation.BayesianMove;
    internal const RandomStreamOperation Prior = RandomStreamOperation.BayesianPrior;
    internal const RandomStreamOperation Predict = RandomStreamOperation.BayesianPredict;
    internal const RandomStreamOperation Resample = RandomStreamOperation.BayesianResample;
    internal const RandomStreamOperation UpdatePredict = RandomStreamOperation.BayesianUpdatePredict;
    internal const RandomStreamOperation NewGroup = RandomStreamOperation.BayesianNewGroup;
    internal const RandomStreamOperation NewGroupObservation = RandomStreamOperation.BayesianNewGroupObservation;
    internal const RandomStreamOperation GaussianProcess = RandomStreamOperation.BayesianGaussianProcess;
}

internal static class InferenceStreams
{
    internal const string Scheme = PhiloxStreams.Scheme;

    // The full update number belongs in the seed. The child index identifies a chain or prediction row.
    internal static Philox Create(ulong seed, RandomStreamOperation operation, long update, long chain)
    {
        if (operation is < InferenceOperation.Fit or > InferenceOperation.GaussianProcess)
        {
            throw new ArgumentOutOfRangeException(nameof(operation));
        }

        return PhiloxStreams.Create(seed, operation, update, chain);
    }
}
