// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

internal sealed record DivisibleValueTypeGenerationSpec : AddableValueTypeSpec
{
    public override ValueTypeKind ValueTypeKind => ValueTypeKind.Divisible;

    public bool EmitMultiplicationOperator { get; set; } = true;

    public bool EmitDivisionOperator { get; set; } = true;

    public bool EmitModulusOperator { get; set; } = true;
}
