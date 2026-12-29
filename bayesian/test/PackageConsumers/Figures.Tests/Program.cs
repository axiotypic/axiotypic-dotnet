// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

// This culture writes a decimal comma. A figure must not.
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

GalleryCheck.Run();
TraceCheck.Run();
