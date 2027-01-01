// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Where to find the code of a method that no library runs from its settings, and how to start it. It never changes.</summary>
/// <remarks>
/// <para>
/// A plan holds data, so it cannot hold a model or a check that you write as a function. This says which code that is. Nothing
/// here loads or runs the code, and nothing can show that a run used it.
/// </para>
/// <para>
/// The text is a part of the plan, and a <see cref="PublicReport"/> has the whole plan. Do not name a private place.
/// </para>
/// </remarks>
public sealed class MethodCode
{
    private MethodCode(string source, string revision, string entryPoint) => (Source, Revision, EntryPoint) = (source, revision, entryPoint);

    /// <summary>Gets where the code is, such as the address of a repository or the name of a package.</summary>
    public string Source { get; }

    /// <summary>Gets which version of the code it is, such as the full hash of a commit.</summary>
    /// <remarks>It is not the version of the data, which is in <see cref="RunRecord.Revision"/>.</remarks>
    public string Revision { get; }

    /// <summary>Gets what to start in the code to run the method again, such as a command or the name of a function.</summary>
    public string EntryPoint { get; }

    /// <summary>Names one version of some code and what to start in it.</summary>
    /// <param name="source">Where the code is, such as the address of a repository or the name of a package.</param>
    /// <param name="revision">Which version it is. Give the full hash of a commit or the exact version of a package. A branch can
    /// change later, and nothing here can detect that.</param>
    /// <param name="entryPoint">What to start, such as a command or the name of a function.</param>
    /// <exception cref="ArgumentException">A text is blank or is not valid text, or the source is a web address with a user name
    /// or a password.</exception>
    public static MethodCode Create(string source, string revision, string entryPoint)
    {
        PlanText.Require(source, nameof(source));
        PlanText.Require(revision, nameof(revision));
        PlanText.Require(entryPoint, nameof(entryPoint));

        // Some tools write an access token there, and people share a plan. Do not quote it.
        return Uri.TryCreate(source, UriKind.Absolute, out var address) && address.Scheme is "http" or "https" && address.UserInfo.Length > 0
            ? throw new ArgumentException("The web address has a user name or a password. Leave it out.", nameof(source))
            : new MethodCode(source, revision, entryPoint);
    }

    /// <summary>Gives the three texts on one line, in English and in the same form in every culture.</summary>
    public override string ToString() => PlanText.Escape($"'{EntryPoint}' in version '{Revision}' of '{Source}'");
}
