// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="UriAsciiPath"/> values as text.
/// </summary>
[EfCoreValueConverter<UriAsciiPath, string>]
public sealed partial class UriAsciiPathToStringConverter;
