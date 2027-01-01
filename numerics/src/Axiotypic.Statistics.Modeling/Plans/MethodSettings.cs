// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Reads the settings of a method, which can come from someone else's file or from a later version.</summary>
internal sealed class MethodSettings
{
    private MethodSettings(MethodSpec method) => Method = method;

    /// <summary>Gets the method.</summary>
    public MethodSpec Method { get; }

    /// <summary>Finds a method of a plan, and checks that this library knows its kind, its version and the name of each setting.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="kind">The only kind to accept.</param>
    /// <param name="version">The only version to accept.</param>
    /// <param name="names">The name of every setting of this version, including those that a plan can leave out.</param>
    /// <exception cref="ArgumentException">The plan has no such method, or the method is of another kind.</exception>
    /// <exception cref="NotSupportedException">The method has another version or another setting, or it names its own code.</exception>
    public static MethodSettings Open(AnalysisPlan plan, string methodId, string kind, int version, params string[] names)
    {
        var method = plan.FindMethod(methodId)
            ?? throw new ArgumentException($"The plan has no method {PlanText.Show(methodId)}.", nameof(methodId));
        if (method.Kind != kind)
        {
            throw new ArgumentException($"The method {PlanText.Show(method.Id)} is of the kind {PlanText.Show(method.Kind)}, and not '{kind}'.",
                nameof(methodId));
        }

        RefuseCode(method);
        var settings = new MethodSettings(method);
        if (method.Version != version)
        {
            throw settings.Refuse(FormattableString.Invariant($"has version {method.Version}, and this library knows version {version}"));
        }

        return method.Settings.Names.FirstOrDefault(name => !names.Contains(name, StringComparer.Ordinal)) is { } other
            ? throw settings.Refuse($"has a setting {PlanText.Show(other)} that this library does not know")
            : settings;
    }

    /// <summary>Checks that a method names no code of its own. Each library that runs a method of a plan must call this first.</summary>
    /// <remarks>Without it, the record would name code that did not run.</remarks>
    /// <exception cref="NotSupportedException">The method names its own code.</exception>
    public static void RefuseCode(MethodSpec method)
    {
        if (method.Code is not null)
        {
            throw new MethodSettings(method).Refuse("names its own code, and this library would run another");
        }
    }

    /// <summary>Gets whether the plan gives a setting that it can leave out.</summary>
    public bool Has(string name) => Method.Settings.Contains(name);

    /// <summary>Gets a number that must be there and be valid.</summary>
    public double ReadNumber(string name, Predicate<double> isValid) =>
        Method.Settings.TryGetNumber(name, out var value) && isValid(value) ? value : throw Invalid(name);

    /// <summary>Gets a whole number that must be there and not be below the minimum.</summary>
    public int ReadCount(string name, int minimum = 1, int maximum = int.MaxValue) =>
        (int)ReadNumber(name, value => value >= minimum && value <= maximum && double.IsInteger(value));

    /// <summary>Gets a true or false value that must be there.</summary>
    public bool ReadBoolean(string name) => Method.Settings.TryGetBoolean(name, out var value) ? value : throw Invalid(name);

    /// <summary>Requires a setting to have one text, because this version knows no other.</summary>
    public void RequireText(string name, string expected)
    {
        if (!Method.Settings.TryGetText(name, out var value) || value != expected)
        {
            throw Invalid(name);
        }
    }

    /// <summary>Makes the exception for a method that this library cannot run as the plan says.</summary>
    public NotSupportedException Refuse(string problem) => new($"The method {PlanText.Show(Method.Id)} {problem}.");

    private NotSupportedException Invalid(string name) => Refuse($"has no valid value for '{name}'");
}
