// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A range of IP addresses.
/// </summary>
[EquatableValue(Json = ValueJson.String, MaxSerializedCharLength = 64)]
public readonly partial struct Subnet : IEquatableValue<Subnet, IPNetwork>
{
    public static bool IsValidValue(IPNetwork value)
    {
        return true;
    }
}
