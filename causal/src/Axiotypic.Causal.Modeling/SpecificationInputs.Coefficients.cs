// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

internal sealed partial class SpecificationInputs
{
    public void CheckCoefficients(DagVariable treatment)
    {
        var source = _sources.FirstOrDefault(s => s.Role == SourceRole.Predictor && s.Variable == treatment);
        if (source?.Input is not { } treatmentInput)
        {
            return;
        }

        List<CoefficientReference> references = [];
        foreach (var predictor in _sources)
        {
            if (predictor.Role != SourceRole.Predictor || predictor.Variable is not { } variable
                || predictor.Input is not { } input)
            {
                continue;
            }

            // A source can occur in several terms. Read its fitted reference once, in design order.
            var interaction = variable == treatment ? null : predictor.Terms.FirstOrDefault(t =>
                t.Kind == TermKind.Interaction && t.Inputs.Contains(treatmentInput));
            if (interaction is null && _spec.Link != Link.Logit)
            {
                continue;
            }

            var reference = Reference(variable, input);
            if (reference is null)
            {
                Add(new(ModelCode.UnsupportedTerm, "The coefficient reference cannot be read for this input type.",
                    [variable], ModelSeverity.Unverified, predictor.Name, term: interaction ?? predictor.Terms[0]));
                continue;
            }

            references.Add(reference);
            if (interaction is not null)
            {
                Add(new(ModelCode.TreatmentInteraction,
                    $"On the {_spec.Link} scale the treatment main effect uses {reference.Description}. " +
                    "Include the interaction when predicting at other values.",
                    [treatment, variable], ModelSeverity.Advisory, predictor.Name, term: interaction,
                    scale: _spec.Link, references: [reference]));
            }
        }

        if (_spec.Link == Link.Logit)
        {
            var values = references.Count == 0 ? "" : " Reference values are " +
                string.Join(", ", references.Select(r => r.Description)) + ".";
            Add(new(ModelCode.ConditionalOddsRatio,
                $"The treatment terms describe conditional log odds in the fitted coding.{values} " +
                "Average predictions to compare probabilities.",
                [treatment], ModelSeverity.Advisory, source.Name, term: source.Terms.First(t => t.Inputs.Count == 1),
                scale: Link.Logit, references: [.. references]));
        }
    }

    // The non-generic DesignInput exposes neither the center nor the reference key. Read the typed
    // encoding directly so the same check works in a trimmed application without reflection.
    private static CoefficientReference? Reference(DagVariable variable, DesignInput input) => input switch
    {
        ContinuousInput<Half> value => Numeric(variable, value.Center),
        ContinuousInput<float> value => Numeric(variable, value.Center),
        ContinuousInput<double> value => Numeric(variable, value.Center),
        ContinuousInput<decimal> value => Numeric(variable, value.Center),
        ContinuousInput<sbyte> value => Numeric(variable, value.Center),
        ContinuousInput<short> value => Numeric(variable, value.Center),
        ContinuousInput<int> value => Numeric(variable, value.Center),
        ContinuousInput<long> value => Numeric(variable, value.Center),
        ContinuousInput<byte> value => Numeric(variable, value.Center),
        ContinuousInput<ushort> value => Numeric(variable, value.Center),
        ContinuousInput<uint> value => Numeric(variable, value.Center),
        ContinuousInput<ulong> value => Numeric(variable, value.Center),
        ContinuousInput<Int128> value => Numeric(variable, value.Center),
        ContinuousInput<UInt128> value => Numeric(variable, value.Center),
        ContinuousInput<nint> value => Numeric(variable, value.Center),
        ContinuousInput<nuint> value => Numeric(variable, value.Center),
        ContinuousInput<BigInteger> value => Numeric(variable, value.Center),
        ContinuousInput<DateTime64> value => Numeric(variable, value.Center),
        ContinuousInput<NaFloat<Half>> value => Numeric(variable, value.Center),
        ContinuousInput<NaFloat<float>> value => Numeric(variable, value.Center),
        ContinuousInput<NaFloat<double>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<sbyte>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<short>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<int>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<long>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<byte>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<ushort>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<uint>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<ulong>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<Int128>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<UInt128>> value => Numeric(variable, value.Center),
        ContinuousInput<NaInt<DateTime64>> value => Numeric(variable, value.Center),
        CategoricalInput<Half> value => Category(variable, value),
        CategoricalInput<float> value => Category(variable, value),
        CategoricalInput<double> value => Category(variable, value),
        CategoricalInput<decimal> value => Category(variable, value),
        CategoricalInput<sbyte> value => Category(variable, value),
        CategoricalInput<short> value => Category(variable, value),
        CategoricalInput<int> value => Category(variable, value),
        CategoricalInput<long> value => Category(variable, value),
        CategoricalInput<byte> value => Category(variable, value),
        CategoricalInput<ushort> value => Category(variable, value),
        CategoricalInput<uint> value => Category(variable, value),
        CategoricalInput<ulong> value => Category(variable, value),
        CategoricalInput<Int128> value => Category(variable, value),
        CategoricalInput<UInt128> value => Category(variable, value),
        CategoricalInput<nint> value => Category(variable, value),
        CategoricalInput<nuint> value => Category(variable, value),
        CategoricalInput<BigInteger> value => Category(variable, value),
        CategoricalInput<NaFloat<Half>> value => Category(variable, value),
        CategoricalInput<NaFloat<float>> value => Category(variable, value),
        CategoricalInput<NaFloat<double>> value => Category(variable, value),
        CategoricalInput<NaInt<sbyte>> value => Category(variable, value),
        CategoricalInput<NaInt<short>> value => Category(variable, value),
        CategoricalInput<NaInt<int>> value => Category(variable, value),
        CategoricalInput<NaInt<long>> value => Category(variable, value),
        CategoricalInput<NaInt<byte>> value => Category(variable, value),
        CategoricalInput<NaInt<ushort>> value => Category(variable, value),
        CategoricalInput<NaInt<uint>> value => Category(variable, value),
        CategoricalInput<NaInt<ulong>> value => Category(variable, value),
        CategoricalInput<NaInt<Int128>> value => Category(variable, value),
        CategoricalInput<NaInt<UInt128>> value => Category(variable, value),
        CategoricalInput<string> value => Category(variable, value),
        CategoricalInput<bool> value => Category(variable, value),
        CategoricalInput<char> value => Category(variable, value),
        CategoricalInput<DateTime> value => Category(variable, value),
        CategoricalInput<DateTimeOffset> value => Category(variable, value),
        CategoricalInput<DateTime64> value => Category(variable, value),
        CategoricalInput<DateOnly> value => Category(variable, value),
        CategoricalInput<Guid> value => Category(variable, value),
        CategoricalInput<NaValue<string>> value => Category(variable, value),
        CategoricalInput<NaValue<bool>> value => Category(variable, value),
        CategoricalInput<NaValue<char>> value => Category(variable, value),
        CategoricalInput<NaValue<decimal>> value => Category(variable, value),
        CategoricalInput<NaValue<DateOnly>> value => Category(variable, value),
        CategoricalInput<NaValue<DateTime>> value => Category(variable, value),
        CategoricalInput<NaValue<DateTimeOffset>> value => Category(variable, value),
        CategoricalInput<NaInt<DateTime64>> value => Category(variable, value),
        _ => null
    };

    private static CoefficientReference Numeric(DagVariable variable, double center) =>
        new(variable, center, string.Create(CultureInfo.InvariantCulture, $"{MessageText.Describe(variable.Id)} = {center}"));

    private static CoefficientReference Category<T>(DagVariable variable, CategoricalInput<T> input)
        where T : notnull, IEquatable<T>
    {
        var id = MessageText.Describe(variable.Id);
        if (input.ReferenceIndex is { } index)
        {
            var key = input.Levels.Keys[index];
            // Preserve the original key and offset. The default timestamp format omits fractional seconds.
            object label = key switch
            {
                NaValue<DateOnly> day => day.Value,
                NaValue<DateTime> date => date.Value,
                NaValue<DateTimeOffset> instant => instant.Value,
                _ => key
            };
            var text = label is DateOnly or DateTime or DateTimeOffset
                ? string.Create(CultureInfo.InvariantCulture, $"{label:O}")
                : string.Create(CultureInfo.InvariantCulture, $"{label}");
            return new(variable, key, $"{id} = {MessageText.Describe(text)}");
        }

        var reference = input.Kind == CodingKind.Sum
            ? $"the average across levels of {id}"
            : $"all indicators for {id} equal to zero (no observed level)";
        return new(variable, null, reference);
    }
}
