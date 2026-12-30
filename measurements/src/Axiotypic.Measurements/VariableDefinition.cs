// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Values.Units;

namespace Axiotypic.Measurements;

/// <summary>An immutable definition of a variable whose stored values have type <typeparamref name="T"/>.</summary>
public sealed class VariableDefinition<T> : ICatalogEntry where T : notnull
{
    private readonly DomainDescription description;

    internal VariableDefinition(DefinitionId id, MeasurementScale scale, IValueDomain<T> domain,
        DomainDescription description, VariableMetadata? metadata, UnitDefinition? storageUnit = null)
    {
        DefinitionId.Validate(id);
        ScaleRules.Validate(scale);
        Id = id;
        Scale = scale;
        Domain = domain;
        this.description = description;
        Metadata = metadata ?? new VariableMetadata();
        StorageUnit = storageUnit;
    }

    /// <inheritdoc/>
    public DefinitionId Id { get; }

    /// <inheritdoc/>
    public MeasurementScale Scale { get; }

    /// <inheritdoc/>
    public Type ValueType => typeof(T);

    /// <inheritdoc/>
    public UnitDefinition? StorageUnit { get; }

    /// <inheritdoc/>
    public VariableMetadata Metadata { get; }

    /// <inheritdoc/>
    public DomainKind DomainKind => description.Kind;

    /// <summary>The typed domain for checking stored values.</summary>
    public IValueDomain<T> Domain { get; }

    /// <inheritdoc/>
    public DomainDescription DescribeDomain() => description;

    /// <summary>Checks a stored value, reporting the affected definition on failure.</summary>
    /// <remarks>Exceptions from a custom domain's membership test propagate to the caller.</remarks>
    public bool TryValidate(T value, [NotNullWhen(false)] out ValidationIssue? issue)
    {
        issue = value is not null && Domain.Contains(value)
            ? null
            : new ValidationIssue("OutOfDomain", "value", "The value is outside the declared domain.", Id);
        return issue is null;
    }

    /// <summary>Checks a stored value. Convert quantities to the storage unit first.</summary>
    /// <remarks>Exceptions from a custom domain's membership test propagate to the caller.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside the domain.</exception>
    public void Validate(T value)
    {
        if (!TryValidate(value, out var issue))
        {
            throw new ArgumentOutOfRangeException(nameof(value), issue.Message);
        }
    }

    bool ICatalogEntry.CodesEqual(object left, object right) => EqualityComparer<T>.Default.Equals((T)left, (T)right);

    bool ICatalogEntry.HasCategory(CategoryDescription category) =>
        Domain is CategoryDomain<T> domain && domain.TryGetCategory((T)category.Code, out var match)
        && match.Key == category.Key;
}
