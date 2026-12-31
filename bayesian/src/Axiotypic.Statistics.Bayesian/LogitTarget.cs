// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Names the posterior that <see cref="BayesianLogit"/> samples, so that a file can say which one it came from.</summary>
/// <remarks>
/// Starts and warm-up cannot do this. Two posteriors can accept the same starts and adapt in the same way, or reject every start.
/// </remarks>
internal static class LogitTarget
{
    // A saved file has this name. If anything below changes, a new name keeps old and new hashes apart.
    private const string Rule = "logit-target-v1";

    private static readonly SearchValues<char> s_digits = SearchValues.Create("0123456789abcdef");

    /// <summary>Hashes the ordered rows, the formula and the prior of the coefficients.</summary>
    /// <remarks>
    /// It takes the rows and the formula as the study and the plan state them. A center or a scale that the plan learns from the rows
    /// can differ in its last digit between computers, and that must not look like another target. The names of the study and the
    /// plan, the estimands and the settings of the sampler do not change the posterior, so they are not here.
    /// </remarks>
    public static string Identify(BoundAnalysis bound, CoefficientPrior prior)
    {
        var formula = bound.Plan.Description;
        var text = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(text, SavedJson.Options))
        {
            writer.WriteStartObject();
            writer.WriteString("rows", bound.Fingerprint.Rows);
            writer.WriteBoolean("intercept", formula.HasIntercept);
            writer.WriteStartArray("inputs");
            foreach (var input in formula.Inputs)
            {
                input.Write(writer);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("terms");
            foreach (var (left, right) in formula.Terms)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(left);
                writer.WriteStringValue(right);
                writer.WriteEndArray();
            }

            writer.WriteEndArray();

            // Zero has two signs that mean the same here.
            writer.WriteNumber("priorMean", prior.Mean + 0.0);
            writer.WriteNumber("priorStandardDeviation", prior.StandardDeviation);
            writer.WriteEndObject();
        }

        return $"{Rule}:{Convert.ToHexStringLower(SHA256.HashData(text.WrittenSpan))}";
    }

    /// <summary>Whether text has the form of a name from <see cref="Identify"/>.</summary>
    public static bool IsValid(string text) =>
        text.Length == Rule.Length + 1 + (2 * SHA256.HashSizeInBytes) && text.StartsWith(Rule, StringComparison.Ordinal) &&
        text[Rule.Length] == ':' && text.AsSpan(Rule.Length + 1).IndexOfAnyExcept(s_digits) < 0;
}
