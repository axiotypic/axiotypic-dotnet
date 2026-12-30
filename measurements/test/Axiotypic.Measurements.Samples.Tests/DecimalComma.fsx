// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System.Globalization

// Give the script a decimal comma even on systems without installed cultures.
let culture = CultureInfo.InvariantCulture.Clone() :?> CultureInfo
culture.NumberFormat.NumberDecimalSeparator <- ","
CultureInfo.CurrentCulture <- culture
