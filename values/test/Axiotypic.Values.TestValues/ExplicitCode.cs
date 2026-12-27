// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[ComparableValue(RejectDefault = true, ImplicitDowncast = false, Json = ValueJson.String)]
public readonly partial struct ExplicitCode : IComparableValue<ExplicitCode, AsciiChar3>, IUtf8SpanSerializable<ExplicitCode>
{
    private ExplicitCode(AsciiChar3 value, bool skipValidation)
    {
        if (!skipValidation)
        {
            EnsureIsValidValue(value);
        }

        _value = value.ToUpper();
    }

    public static int MaxSerializedCharLength => 3;

    public static int MaxSerializedByteLength => 3;

    public static bool IsValidValue(AsciiChar3 value) => GuardedCode.IsValidValue(value);
}
