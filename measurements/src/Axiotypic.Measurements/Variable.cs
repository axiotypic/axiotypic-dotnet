// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Values.Units;

namespace Axiotypic.Measurements;

/// <summary>Creates validated definitions for numeric, categorical, quantity and custom values.</summary>
public static class Variable
{
    /// <summary>Defines a nominal or ordinal codebook in declaration order.</summary>
    /// <remarks>Copies the array and keeps the category and code references.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The scale is neither nominal nor ordinal.</exception>
    /// <exception cref="ArgumentException">The ID is the default value, there are no categories, one is null, or a key or
    /// code repeats.</exception>
    public static VariableDefinition<T> Categorical<T>(DefinitionId id, MeasurementScale scale,
        params Category<T>[] categories) where T : notnull => Categorical(id, scale, categories, null);

    /// <summary>Defines a nominal or ordinal codebook with optional metadata.</summary>
    /// <remarks>Copies the array and keeps the category and code references.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The scale is neither nominal nor ordinal.</exception>
    /// <exception cref="ArgumentException">The ID is the default value, there are no categories, one is null, or a key or
    /// code repeats.</exception>
    public static VariableDefinition<T> Categorical<T>(DefinitionId id, MeasurementScale scale,
        Category<T>[] categories, VariableMetadata? metadata) where T : notnull
    {
        if (scale is not (MeasurementScale.Nominal or MeasurementScale.Ordinal))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Categories require a nominal or ordinal scale.");
        }

        // Reject an invalid ID before building an index or calling a code's hash function.
        DefinitionId.Validate(id);
        var domain = new CategoryDomain<T>(categories, scale == MeasurementScale.Ordinal);
        var entries = domain.Categories.Select(c => new CategoryDescription(c.Key, c.Code, c.Label)).ToArray();
        var description = new DomainDescription(domain.Kind, categories: ImmutableCollectionsMarshal.AsImmutableArray(entries));
        return new VariableDefinition<T>(id, scale, domain, description, metadata);
    }

    /// <summary>Defines a bounded numeric variable without a storage unit.</summary>
    /// <exception cref="ArgumentException">The ID is the default value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is unspecified or undefined.</exception>
    public static VariableDefinition<T> Numeric<T>(DefinitionId id, MeasurementScale scale,
        NumericDomain<T> domain, VariableMetadata? metadata = null) where T : notnull, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(domain);
        return new VariableDefinition<T>(id, scale, domain,
            new DomainDescription(domain.Kind, domain.Minimum, domain.Maximum), metadata);
    }

    /// <summary>Defines a decimal variable with bounds expressed in the specified storage unit.</summary>
    /// <remarks>
    /// Temperature readings require an interval scale. Absolute quantities use <see cref="KnownUnits.One"/> for counts or
    /// <see cref="KnownUnits.Fraction"/> for fractions.
    /// </remarks>
    /// <exception cref="ArgumentException">The ID is the default value, or the scale does not suit the unit.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is unspecified or undefined.</exception>
    public static VariableDefinition<decimal> Quantity(DefinitionId id, MeasurementScale scale,
        UnitDefinition storageUnit, NumericDomain<decimal> domain, VariableMetadata? metadata = null)
    {
        ArgumentNullException.ThrowIfNull(storageUnit);
        ArgumentNullException.ThrowIfNull(domain);
        if (!ScaleRules.SupportsDifferences(scale) ||
            (storageUnit.Kind == QuantityKind.Temperature && scale != MeasurementScale.Interval) ||
            (scale == MeasurementScale.Absolute && storageUnit != KnownUnits.One && storageUnit != KnownUnits.Fraction))
        {
            throw new ArgumentException("The scale is incompatible with this storage unit.", nameof(scale));
        }

        return new VariableDefinition<decimal>(id, scale, domain,
            new DomainDescription(domain.Kind, domain.Minimum, domain.Maximum), metadata, storageUnit);
    }

    /// <summary>Defines an in-process variable with a deterministic, immutable custom domain.</summary>
    /// <exception cref="ArgumentException">The ID is the default value, or the domain is not of the kind
    /// <see cref="DomainKind.Custom"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is unspecified or undefined.</exception>
    public static VariableDefinition<T> Custom<T>(DefinitionId id, MeasurementScale scale,
        IValueDomain<T> domain, VariableMetadata? metadata = null) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(domain);
        if (domain.Kind != DomainKind.Custom)
        {
            throw new ArgumentException("A custom domain must declare DomainKind.Custom.", nameof(domain));
        }

        return new VariableDefinition<T>(id, scale, domain, new DomainDescription(DomainKind.Custom), metadata);
    }
}
