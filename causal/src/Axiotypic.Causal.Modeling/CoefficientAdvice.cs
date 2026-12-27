// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Causal.Modeling;

internal static class CoefficientAdvice
{
    internal static void Add(RegressionSpec spec, Variable treatment, Dictionary<string, Variable> sources,
        List<ModelDiagnostic> findings)
    {
        var schema = spec.Design.Schema;
        var exposure = schema.Inputs.FirstOrDefault(input => sources.GetValueOrDefault(input.Name) == treatment);
        if (exposure is null)
        {
            return;
        }

        var scale = spec.Link switch
        {
            Link.Logit => "log odds",
            Link.Log => "log mean",
            _ => "response",
        };

        foreach (var term in schema.Terms)
        {
            if (term.Kind != TermKind.Interaction || !term.Inputs.Contains(exposure))
            {
                continue;
            }

            var other = term.Inputs[0] == exposure ? term.Inputs[1] : term.Inputs[0];
            var reference = Reference(other);
            var partner = sources.GetValueOrDefault(other.Name);
            findings.Add(new(ModelCode.TreatmentInteraction, partner is null ? [treatment] : [treatment, partner],
                $"On the {scale} scale the treatment main effect uses {other.Name} = {reference} for this interaction. "
                + "At other values include the interaction when predicting.",
                ModelSeverity.Advisory, exposure.Name, term: term, link: spec.Link, references: [(other.Name, reference)]));
        }

        if (spec.Link == Link.Logit)
        {
            IReadOnlyList<(string Source, string Value)> references =
                [.. schema.Inputs.Select(input => (input.Name, Reference(input)))];
            var values = string.Join(", ", references.Select(item => $"{item.Source} = {item.Value}"));
            findings.Add(new(ModelCode.ConditionalOddsRatio, [treatment],
                $"The treatment coefficient is a conditional log odds contrast in the fitted coding. Reference values are {values}. "
                + "Average predicted probabilities to compare risks.",
                ModelSeverity.Advisory, exposure.Name, term: schema.Term(exposure.Name), link: spec.Link, references: references));
        }
    }

    // The public encodings are generic. Read the fitted values directly for Modeling's built-in numeric and key
    // types without reflection. For other types only the reference on the encoded scale is known.
    private static string Reference(DesignInput input) => input switch
    {
        ContinuousInput<Half> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<float> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<double> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<decimal> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<sbyte> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<short> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<int> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<long> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<byte> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<ushort> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<uint> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<ulong> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaFloat<Half>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaFloat<float>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaFloat<double>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaInt<sbyte>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaInt<short>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaInt<int>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaInt<long>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaInt<byte>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaInt<ushort>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaInt<uint>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        ContinuousInput<NaInt<ulong>> number => number.Center.ToString("R", CultureInfo.InvariantCulture),
        CategoricalInput<string> factor => Category(factor),
        CategoricalInput<bool> factor => Category(factor),
        CategoricalInput<NaValue<string>> factor => Category(factor),
        CategoricalInput<NaValue<bool>> factor => Category(factor),
        CategoricalInput<sbyte> factor => Category(factor),
        CategoricalInput<short> factor => Category(factor),
        CategoricalInput<int> factor => Category(factor),
        CategoricalInput<long> factor => Category(factor),
        CategoricalInput<byte> factor => Category(factor),
        CategoricalInput<ushort> factor => Category(factor),
        CategoricalInput<uint> factor => Category(factor),
        CategoricalInput<ulong> factor => Category(factor),
        CategoricalInput<NaInt<sbyte>> factor => Category(factor),
        CategoricalInput<NaInt<short>> factor => Category(factor),
        CategoricalInput<NaInt<int>> factor => Category(factor),
        CategoricalInput<NaInt<long>> factor => Category(factor),
        CategoricalInput<NaInt<byte>> factor => Category(factor),
        CategoricalInput<NaInt<ushort>> factor => Category(factor),
        CategoricalInput<NaInt<uint>> factor => Category(factor),
        CategoricalInput<NaInt<ulong>> factor => Category(factor),
        CategoricalInput<float> factor => Category(factor),
        CategoricalInput<double> factor => Category(factor),
        CategoricalInput<decimal> factor => Category(factor),
        _ => "zero on the encoded scale",
    };

    private static string Category<T>(CategoricalInput<T> input) where T : notnull, IEquatable<T> =>
        input.Kind switch
        {
            CodingKind.Sum => "average over levels (sum coding)",
            CodingKind.Indicators => "all indicators zero (no observed level)",
            _ => Convert.ToString(input.Levels.Keys[input.ReferenceIndex!.Value], CultureInfo.InvariantCulture)!,
        };
}
