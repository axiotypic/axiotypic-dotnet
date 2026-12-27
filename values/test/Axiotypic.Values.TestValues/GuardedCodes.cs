// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

// Use the same storage, normalization and UTF-8 contract as CurrencyCode, with a one-code vocabulary.
[ComparableValue(RejectDefault = true, Json = ValueJson.String)]
public readonly partial struct GuardedCode : IComparableValue<GuardedCode, AsciiChar3>, IUtf8SpanSerializable<GuardedCode>
{
    private GuardedCode(AsciiChar3 value, bool skipValidation)
    {
        if (!skipValidation)
        {
            EnsureIsValidValue(value);
        }

        _value = value.ToUpper();
    }

    public static int MaxSerializedCharLength => 3;

    public static int MaxSerializedByteLength => 3;

    public static bool IsValidValue(AsciiChar3 value) => value.ToUpper() == (AsciiChar3)"USD";
}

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
