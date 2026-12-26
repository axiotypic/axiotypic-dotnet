// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="Tag"/> values as text.
/// </summary>
[EfCoreValueConverter<Tag, string>]
public sealed partial class TagToStringConverter;
