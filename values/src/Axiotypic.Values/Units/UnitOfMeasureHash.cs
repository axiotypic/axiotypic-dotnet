// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Hashing;

namespace Axiotypic.Values.Units;

internal static class UnitOfMeasureHash
{
    // Hashes can be stored, so the parts and their order must not change. The caller supplies the name, because
    // some units hash a name that they had in an earlier release.
    public static ulong Combine(UnitOfMeasure<double> unit, string name)
    {
        var provider = RepeatableHash64Provider.Default;

        return provider.CombineHashCodes(
            provider.GetRepeatableHashCode(unit.BaseUnits),
            provider.GetRepeatableHashCode(unit.Abbreviation),
            provider.GetRepeatableHashCode(name));
    }
}
