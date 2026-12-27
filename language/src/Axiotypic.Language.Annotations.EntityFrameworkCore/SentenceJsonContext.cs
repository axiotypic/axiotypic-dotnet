// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(Sentence))]
[JsonSerializable(typeof(Token))]
[JsonSerializable(typeof(Word))]
internal sealed partial class SentenceJsonContext : JsonSerializerContext;
