// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Measurements;
using Axiotypic.Values.Units;

namespace Axiotypic.Observations;

/// <summary>Records validated values, exact quantities and explicit missing responses.</summary>
public static class Observation
{
    /// <summary>Records a value already expressed in the definition's storage representation.</summary>
    /// <remarks>Reference values are stored without copying. Exceptions from a custom domain reach the caller.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The stored value is outside the domain.</exception>
    public static Observation<T> RecordStored<T>(VariableDefinition<T> definition, ObservationContext context,
        T value) where T : notnull
    {
        if (TryRecordStored(definition, context, value, out var observation, out var issue))
        {
            return observation;
        }

        throw new ArgumentOutOfRangeException(nameof(value), issue.Message);
    }

    /// <summary>Checks a stored value and returns an observation or an OutOfDomain issue.</summary>
    /// <remarks>Reference values are stored without copying. Exceptions from a custom domain reach the caller.</remarks>
    public static bool TryRecordStored<T>(VariableDefinition<T> definition, ObservationContext context, T value,
        [NotNullWhen(true)] out Observation<T>? observation,
        [NotNullWhen(false)] out ValidationIssue? issue) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(value);
        if (!definition.TryValidate(value, out issue))
        {
            observation = null;
            return false;
        }

        observation = new Observation<T>(definition, context, value);
        return true;
    }

    /// <summary>Converts a quantity exactly to the storage unit before checking the stored amount.</summary>
    /// <exception cref="ArgumentException">The definition has no storage unit or the quantity kinds differ.</exception>
    /// <exception cref="NotSupportedException">The conversion is unsupported.</exception>
    /// <exception cref="ArithmeticException">The conversion requires rounding.</exception>
    /// <exception cref="OverflowException">The converted amount exceeds the decimal range.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The converted amount is outside the domain.</exception>
    public static Observation<decimal> RecordQuantity(VariableDefinition<decimal> definition,
        ObservationContext context, DecimalQuantity input)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(input);
        var unit = definition.StorageUnit ?? throw new ArgumentException("A storage unit is required.", nameof(definition));
        if (input.Unit.Kind != unit.Kind)
        {
            throw new ArgumentException("The quantity and the storage unit have different kinds.", nameof(input));
        }

        var stored = input.Unit == unit ? input : UnitConverter.ConvertExact(input, unit);
        return TryRecordStored(definition, context, stored.Amount, out var observation, out var issue)
            ? observation
            : throw new ArgumentOutOfRangeException(nameof(input), issue.Message);
    }

    /// <summary>Tries to record an exact quantity. Reports unit, conversion or domain errors without the input value.</summary>
    public static bool TryRecordQuantity(VariableDefinition<decimal> definition, ObservationContext context,
        DecimalQuantity input, [NotNullWhen(true)] out Observation<decimal>? observation,
        [NotNullWhen(false)] out ValidationIssue? issue)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(input);
        observation = null;
        if (definition.StorageUnit is not { } unit)
        {
            issue = new ValidationIssue("MissingStorageUnit", "definition.storageUnit",
                "A storage unit is required.", definition.Id);
            return false;
        }

        var stored = input;
        if (input.Unit != unit && !UnitConverter.TryConvertExact(input, unit, out stored, out var error))
        {
            string path = error is ConversionError.WrongKind or ConversionError.UnsupportedConversion
                ? "input.unit" : "input.amount";
            issue = new ValidationIssue(error.ToString(), path,
                "The quantity cannot be converted exactly to the storage unit.", definition.Id)
            {
                ConversionError = error,
            };
            return false;
        }

        return TryRecordStored(definition, context, stored.Amount, out observation, out issue);
    }

    /// <summary>Records an explicit absence without manufacturing a stored value.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The reason is <see cref="MissingReason.Unspecified"/> or undefined.</exception>
    public static Observation<T> Missing<T>(VariableDefinition<T> definition, ObservationContext context,
        MissingReason reason) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(context);
        if (reason == MissingReason.Unspecified || !Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        return new Observation<T>(definition, context, reason);
    }
}
