// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Localization.Functional.Tests.Resources;
using Axiotypic.Localization.Resources;

namespace Axiotypic.Localization.Functional.Tests;

[ResourceProvider(typeof(Strings))]
internal partial class ResourceProvider
{
    private const string __AxiotypicResourceFormatEnumerator_ = "declared-member";

    internal static string DeclaredMember() => __AxiotypicResourceFormatEnumerator_;
}
