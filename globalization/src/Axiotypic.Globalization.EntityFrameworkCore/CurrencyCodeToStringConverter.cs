// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="CurrencyCode"/> values as text in uppercase.
/// </summary>
[EfCoreValueConverter<CurrencyCode, string>]
public sealed partial class CurrencyCodeToStringConverter;
