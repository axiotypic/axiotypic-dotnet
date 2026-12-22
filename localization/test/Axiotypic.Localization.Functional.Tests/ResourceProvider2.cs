// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Localization.Functional.Tests.Resources;
using Axiotypic.Localization.Resources;

namespace Axiotypic.Localization.Functional.Tests;

[ResourceProvider(typeof(Strings2))]
internal sealed partial class ResourceProvider2
{
    public ResourceProvider2()
    {
        ReadByConstructor = GetString("Strings2IsDifferentToStrings", CultureInfo.InvariantCulture);
    }

    public string ReadByConstructor { get; }
}
