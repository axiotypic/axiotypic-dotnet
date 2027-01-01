// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// Rejects zero but does not set <see cref="ValueAttribute.RejectDefault"/>, so only a check of the number can tell that
/// the default is invalid.
/// </summary>
[EquatableValue(Json = ValueJson.Number)]
public readonly partial struct PositiveCount : IEquatableValue<PositiveCount, int>
{
    public static int MaxSerializedCharLength => 11;

    public static bool IsValidValue(int value)
    {
        return value > 0;
    }
}
