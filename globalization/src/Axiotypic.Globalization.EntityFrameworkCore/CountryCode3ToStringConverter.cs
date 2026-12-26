// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="CountryCode3"/> values as text in uppercase.
/// </summary>
[EfCoreValueConverter<CountryCode3, string>]
public sealed partial class CountryCode3ToStringConverter;
