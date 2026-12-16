// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives;

namespace Axiotypic.Values.TestValues;

/// <summary>
/// An enumerated string-backed value with a closed set of known values, mirroring
/// the shape of production status/role values (for example, <c>NoteStatus</c>).
/// </summary>
[EquatableValue(Json = ValueJson.String)]
public readonly partial struct TrafficLight
    : IEquatableValue<TrafficLight, AsciiString>,
      IEnumeratedValue<TrafficLight>
{
    public static int MaxSerializedCharLength => 8;

    public static bool IsValidValue(AsciiString value)
    {
        return Lookup.ContainsKey(value);
    }

    public static readonly TrafficLight Red = new((AsciiString)"red", true);

    public static readonly TrafficLight Amber = new((AsciiString)"amber", true);

    public static readonly TrafficLight Green = new((AsciiString)"green", true);

    public static IReadOnlyCollection<TrafficLight> All { get; } =
    [
        Red,
        Amber,
        Green,
    ];

    public static readonly IReadOnlyDictionary<AsciiString, TrafficLight> Lookup =
        All.ToDictionary(value => value._value);
}
