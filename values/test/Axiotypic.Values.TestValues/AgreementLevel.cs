// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[ComparableValue(Json = ValueJson.Number)]
public readonly partial struct AgreementLevel : IComparableValue<AgreementLevel, int>
{
    public static int MaxSerializedCharLength => 2;

    public static int MaxSerializedByteLength => MaxSerializedCharLength;

    public static readonly AgreementLevel DisagreeStrongly = new(-2);
    public static readonly AgreementLevel Disagree = new(-1);
    public static readonly AgreementLevel NeitherAgreeNorDisagree = new(0);
    public static readonly AgreementLevel Agree = new(1);
    public static readonly AgreementLevel AgreeStrongly = new(2);

    public static IEnumerable<AgreementLevel> ValidValues { get; } =
    [
        DisagreeStrongly,
        Disagree,
        NeitherAgreeNorDisagree,
        Agree,
        AgreeStrongly
    ];

    public static bool IsValidValue(int value)
    {
        return value is >= (-2) and <= 2;
    }
}
