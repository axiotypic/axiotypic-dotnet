// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="LanguageCode2"/> values as text in lowercase.
/// </summary>
[EfCoreValueConverter<LanguageCode2, string>]
public sealed partial class LanguageCode2ToStringConverter;
