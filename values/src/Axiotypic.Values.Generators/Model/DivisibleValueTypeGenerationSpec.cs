// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

internal sealed record DivisibleValueTypeGenerationSpec : AddableValueTypeSpec
{
    public bool ImplementsMultiplyOperators { get; set; }

    public bool ImplementsDivisionOperators { get; set; }

    public bool ImplementsModulusOperators { get; set; }
}
