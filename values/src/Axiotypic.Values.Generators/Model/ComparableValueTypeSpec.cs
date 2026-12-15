// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

internal record ComparableValueTypeSpec : EquatableValueTypeSpec
{
    public override ValueTypeKind ValueTypeKind => ValueTypeKind.Comparable;

    public bool EmitCompareToMethod { get; set; } = true;

    public bool EmitCompareToObjectMethod { get; set; } = true;

    public bool EmitComparisonOperators { get; set; } = true;
}
