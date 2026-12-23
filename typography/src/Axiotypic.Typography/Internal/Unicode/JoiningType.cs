// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Unicode;

/// <summary>
/// How a letter of a cursive script connects to its neighbors: the Unicode property Joining_Type.
/// </summary>
internal enum JoiningType
{
    /// <summary>Connects on neither side.</summary>
    NonJoining,

    /// <summary>Has no effect on joining, as for a combining mark.</summary>
    Transparent,

    /// <summary>Connects on both sides.</summary>
    DualJoining,

    /// <summary>Connects only to the letter before it.</summary>
    RightJoining,

    /// <summary>Connects only to the letter after it.</summary>
    LeftJoining,

    /// <summary>Makes the letters on both sides connect, as a tatweel does.</summary>
    JoinCausing,
}
