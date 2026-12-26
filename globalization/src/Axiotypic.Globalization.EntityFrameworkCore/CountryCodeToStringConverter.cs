// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="CountryCode"/> values as text in uppercase.
/// </summary>
[EfCoreValueConverter<CountryCode, string>]
public sealed partial class CountryCodeToStringConverter;
