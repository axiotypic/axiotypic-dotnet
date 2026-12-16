// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.Values.TestValues;

[EquatableValue]
public readonly partial struct NominalInt64 : IEquatableValue<NominalInt64, long>
{
    public static int MaxSerializedCharLength => 128; // TODO

    public static int MaxSerializedByteLength => 128; // TODO

    public static IEnumerable<NominalInt64> ValueSet => [default];

    public static bool IsValidValue(long value)
    {
        return value == 0;
    }
}
