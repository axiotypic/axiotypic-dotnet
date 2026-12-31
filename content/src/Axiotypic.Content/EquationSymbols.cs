// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;

namespace Axiotypic.Content;

/// <summary>The letters, signs and names that an equation can have, and what each looks like in every format.</summary>
internal static class EquationSymbols
{
    // LaTeX defines these names in https://mirrors.ctan.org/macros/latex/base/ltmath.dtx. The subscript of a name in the second list
    // goes below it, because its definition does not have \nolimits.
    private static readonly string[] s_functions =
    [
        "arccos", "arcsin", "arctan", "arg", "cos", "cosh", "cot", "coth", "csc", "deg", "dim", "exp", "hom", "ker", "lg", "ln",
        "log", "sec", "sin", "sinh", "tan", "tanh",
    ];

    private static readonly string[] s_limits = ["det", "gcd", "inf", "lim", "liminf", "limsup", "max", "min", "Pr", "sup"];

    // A second form of a letter has the plain name of the first, so that text has epsilon and not varepsilon.
    private static readonly (string Name, char Character)[] s_greek =
    [
        ("alpha", 'α'), ("beta", 'β'), ("gamma", 'γ'), ("delta", 'δ'), ("epsilon", 'ϵ'), ("varepsilon", 'ε'), ("zeta", 'ζ'),
        ("eta", 'η'), ("theta", 'θ'), ("vartheta", 'ϑ'), ("iota", 'ι'), ("kappa", 'κ'), ("lambda", 'λ'), ("mu", 'μ'), ("nu", 'ν'),
        ("xi", 'ξ'), ("pi", 'π'), ("varpi", 'ϖ'), ("rho", 'ρ'), ("varrho", 'ϱ'), ("sigma", 'σ'), ("varsigma", 'ς'), ("tau", 'τ'),
        ("upsilon", 'υ'), ("phi", 'ϕ'), ("varphi", 'φ'), ("chi", 'χ'), ("psi", 'ψ'), ("omega", 'ω'),
        ("Gamma", 'Γ'), ("Delta", 'Δ'), ("Theta", 'Θ'), ("Lambda", 'Λ'), ("Xi", 'Ξ'), ("Pi", 'Π'), ("Sigma", 'Σ'),
        ("Upsilon", 'Υ'), ("Phi", 'Φ'), ("Psi", 'Ψ'), ("Omega", 'Ω'),
    ];

    // The Tex of a sign can differ from what the author wrote, so that nothing in it can end a table cell or start a link.
    private static readonly FrozenDictionary<char, EquationSymbol> s_signs = new Dictionary<char, EquationSymbol>
    {
        ['+'] = new("+", "+", "+", SymbolKind.Additive),
        ['-'] = new("-", "\u2212", "-", SymbolKind.Additive),
        ['*'] = new(@"\ast", "\u2217", "*", SymbolKind.Multiplicative),
        ['='] = new("=", "=", "=", SymbolKind.Relation),
        ['<'] = new("<", "<", "<", SymbolKind.Relation),
        ['>'] = new(">", ">", ">", SymbolKind.Relation),
        [':'] = new(":", ":", ":", SymbolKind.Relation),
        ['('] = new("(", "(", "(", SymbolKind.Open),
        [')'] = new(")", ")", ")", SymbolKind.Close),
        ['['] = new(@"\lbrack", "[", "[", SymbolKind.Open),
        [']'] = new(@"\rbrack", "]", "]", SymbolKind.Close),
        ['|'] = new(@"\vert", "|", "|", SymbolKind.Mark),
        ['/'] = new("/", "/", "/", SymbolKind.Mark),
        ['!'] = new("!", "!", "!", SymbolKind.Mark),
        [','] = new(",", ",", ",", SymbolKind.Comma),
        [';'] = new(";", ";", ";", SymbolKind.Comma),
        ['.'] = new(".", ".", ".", SymbolKind.End),
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, EquationSymbol> s_commands = Commands().ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>What a character stands for on its own, or <see langword="null"/> if an equation cannot have it.</summary>
    public static EquationSymbol? Sign(char character) => s_signs.GetValueOrDefault(character);

    /// <summary>What a command without arguments stands for, or <see langword="null"/> if an equation cannot have it.</summary>
    /// <param name="name">The name, without its backslash.</param>
    public static EquationSymbol? Command(string name) => s_commands.GetValueOrDefault(name);

    /// <summary>A function with a name of the author's choice.</summary>
    /// <param name="name">The name, in letters and digits.</param>
    public static EquationSymbol Function(string name) =>
        // GitHub has refused \operatorname: https://github.com/github/markup/issues/1688. TeX defines it as this.
        new(@"\mathop{\mathrm{" + name + "}}", name, name, SymbolKind.Function);

    private static Dictionary<string, EquationSymbol> Commands()
    {
        var commands = new Dictionary<string, EquationSymbol>(StringComparer.Ordinal)
        {
            ["{"] = new(@"\lbrace", "{", "{", SymbolKind.Open),
            ["}"] = new(@"\rbrace", "}", "}", SymbolKind.Close),
            ["sum"] = new(@"\sum", "∑", "sum", SymbolKind.Sum),
            ["pm"] = new(@"\pm", "±", "+/-", SymbolKind.Additive),
            ["times"] = new(@"\times", "×", "*", SymbolKind.Multiplicative),
            ["cdot"] = new(@"\cdot", "⋅", "*", SymbolKind.Multiplicative),
            ["ne"] = new(@"\ne", "≠", "!=", SymbolKind.Relation),
            ["le"] = new(@"\le", "≤", "<=", SymbolKind.Relation),
            ["ge"] = new(@"\ge", "≥", ">=", SymbolKind.Relation),
            ["approx"] = new(@"\approx", "≈", "~=", SymbolKind.Relation),
            ["sim"] = new(@"\sim", "∼", "~", SymbolKind.Relation),
            ["propto"] = new(@"\propto", "∝", "proportional to", SymbolKind.Relation),
            ["in"] = new(@"\in", "∈", "in", SymbolKind.Relation),
            ["to"] = new(@"\to", "→", "->", SymbolKind.Relation),
            ["mid"] = new(@"\mid", "∣", "|", SymbolKind.Relation),
            ["infty"] = new(@"\infty", "∞", "infinity", SymbolKind.Upright),
            ["ldots"] = new(@"\ldots", "…", "...", SymbolKind.Upright),
            ["cdots"] = new(@"\cdots", "⋯", "...", SymbolKind.Upright),
        };
        (commands["neq"], commands["leq"], commands["geq"], commands["dots"]) = (commands["ne"], commands["le"], commands["ge"], commands["ldots"]);
        foreach (var (name, character) in s_greek)
        {
            var plain = name.StartsWith("var", StringComparison.Ordinal) ? name["var".Length..] : name;
            commands[name] = new($@"\{name}", character.ToString(), plain, char.IsAsciiLetterUpper(name[0]) ? SymbolKind.Upright : SymbolKind.Letter);
        }

        foreach (var name in s_functions)
        {
            commands[name] = new($@"\{name}", name, name, SymbolKind.Function);
        }

        foreach (var name in s_limits)
        {
            // LaTeX has a thin space, a sixth of an em, in lim inf and lim sup.
            var shown = name.Length is 6 ? $"{name[..3]}\u2006{name[3..]}" : name;
            commands[name] = new($@"\{name}", shown, name, SymbolKind.Limit);
        }

        return commands;
    }
}
