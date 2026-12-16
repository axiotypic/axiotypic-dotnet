// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

/// <summary>
/// How to emit a public member that the value type may implement for itself.
/// </summary>
internal enum MemberEmission
{
    /// <summary>The type does not implement the member, so emit the default implementation.</summary>
    Default,

    /// <summary>The type implements the member explicitly, so emit a public member that calls it.</summary>
    ForwardToInterface,

    /// <summary>The type declares the public member, so emit nothing.</summary>
    None,
}
