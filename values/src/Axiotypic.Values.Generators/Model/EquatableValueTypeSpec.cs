// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

internal record EquatableValueTypeSpec : ValueTypeSpec
{
    public override ValueTypeKind ValueTypeKind => ValueTypeKind.Equatable;

    // TODO: sets?
}
