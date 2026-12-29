// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Units;

namespace Axiotypic.Measurements;

/// <summary>A variable that can be inspected without knowing its stored type.</summary>
public interface IVariableDefinition
{
    /// <summary>The exact key and revision.</summary>
    DefinitionId Id { get; }

    /// <summary>The declared interpretation of values.</summary>
    MeasurementScale Scale { get; }

    /// <summary>The CLR type of a present value.</summary>
    Type ValueType { get; }

    /// <summary>The storage unit for a quantity, otherwise null.</summary>
    UnitDefinition? StorageUnit { get; }

    /// <summary>Property, population and presentation metadata.</summary>
    VariableMetadata Metadata { get; }

    /// <summary>How the domain is represented.</summary>
    DomainKind DomainKind { get; }

    /// <summary>Describes the bounds or categories for inspection.</summary>
    DomainDescription DescribeDomain();
}

// Only the validated definitions made by Variable can participate in typed resolution.
internal interface ICatalogEntry : IVariableDefinition
{
    bool CodesEqual(object left, object right);
    bool HasCategory(CategoryDescription category);
}
