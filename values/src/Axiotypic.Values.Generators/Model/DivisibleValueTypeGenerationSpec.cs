// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

internal sealed record DivisibleValueTypeGenerationSpec : AddableValueTypeSpec
{
    public bool UseGenericMultiply { get; set; }

    public bool UseGenericDivision { get; set; }

    public bool UseGenericModulus { get; set; }
}
