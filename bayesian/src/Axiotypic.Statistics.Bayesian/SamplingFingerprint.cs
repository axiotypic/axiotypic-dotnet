// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Ties the file of a sampling record to the record of the run that made it.</summary>
internal static class SamplingFingerprint
{
    /// <summary>The name of the detail of an outcome that holds the fingerprint.</summary>
    public const string Detail = "samplingRecordSha256";

    /// <summary>Hashes the exact bits of every start and every warm-up, in the order of the chains.</summary>
    /// <remarks>
    /// It leaves out the seed, the settings and the target, so compare those with the study and its plan. It also leaves out the
    /// number of workers, which does not change the chains.
    /// </remarks>
    public static string Compute(SamplingRecord sampling)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write(sampling.Initialization);
        writer.Write(sampling.Succeeded);
        writer.Write(sampling.CoordinateCount);
        foreach (var chain in sampling.Chains)
        {
            writer.Write(chain.Attempts.Length);
            foreach (var attempt in chain.Attempts)
            {
                writer.Write((int)attempt.Status);
                Write(attempt.Position.AsSpan());
            }

            writer.Write(chain.Warmup is not null);
            if (chain.Warmup is { } warmup)
            {
                writer.Write(warmup.InitialStepSize);
                writer.Write(warmup.StepSize);
                Write(warmup.InverseMass.AsSpan());
                writer.Write(warmup.MassUpdates);
                writer.Write(warmup.MeanAcceptance);
                writer.Write(warmup.Divergences);
                writer.Write(warmup.MaximumDepthHits);
                writer.Write(warmup.LeapfrogSteps);
            }
        }

        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length))));

        void Write(ReadOnlySpan<double> values)
        {
            foreach (var value in values)
            {
                writer.Write(value);
            }
        }
    }
}
