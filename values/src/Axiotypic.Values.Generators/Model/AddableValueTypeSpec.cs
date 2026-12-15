// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

internal record AddableValueTypeSpec : ComparableValueTypeSpec
{
    public override ValueTypeKind ValueTypeKind => ValueTypeKind.Addable;

    public bool EmitAdditionOperator { get; set; } = true;

    public bool EmitDecrementOperator { get; set; } = true;

    public bool EmitIncrementOperator { get; set; } = true;

    public bool EmitSubtractionOperator { get; set; } = true;

    public bool EmitUnaryPlusOperator { get; set; } = true;

    public bool EmitUnaryNegationOperator { get; set; } = true;

    public bool UseDefaultUnaryNegationImplementation { get; set; }
}
