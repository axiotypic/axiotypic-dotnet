// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>Reads one value of <typeparamref name="T"/> at the reader's current token.</summary>
internal delegate T JsonValueReader<T>(ref Utf8JsonReader reader);

/// <summary>Writes one value of <typeparamref name="T"/>.</summary>
internal delegate void JsonValueWriter<T>(Utf8JsonWriter writer, T value);
