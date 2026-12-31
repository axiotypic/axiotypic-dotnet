// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Content.Tests;

/// <summary>What each part of TeX becomes in every format, and what is refused.</summary>
public sealed partial class EquationTests
{
    /// <summary>
    /// The commands and signs without arguments, with what a page and plain text show. The characters are those that MathJax 3.2
    /// gives for the same TeX, apart from <c>|</c>, for which it uses another character. The words in plain text are our own.
    /// </summary>
    public static TheoryData<string, string, string> Symbols { get; } = new()
    {
        { @"\alpha", "α", "alpha" }, { @"\beta", "β", "beta" }, { @"\gamma", "γ", "gamma" }, { @"\delta", "δ", "delta" },
        { @"\epsilon", "ϵ", "epsilon" }, { @"\varepsilon", "ε", "epsilon" }, { @"\zeta", "ζ", "zeta" }, { @"\eta", "η", "eta" },
        { @"\theta", "θ", "theta" }, { @"\vartheta", "ϑ", "theta" }, { @"\iota", "ι", "iota" }, { @"\kappa", "κ", "kappa" },
        { @"\lambda", "λ", "lambda" }, { @"\mu", "μ", "mu" }, { @"\nu", "ν", "nu" }, { @"\xi", "ξ", "xi" }, { @"\pi", "π", "pi" },
        { @"\varpi", "ϖ", "pi" }, { @"\rho", "ρ", "rho" }, { @"\varrho", "ϱ", "rho" }, { @"\sigma", "σ", "sigma" },
        { @"\varsigma", "ς", "sigma" }, { @"\tau", "τ", "tau" }, { @"\upsilon", "υ", "upsilon" }, { @"\phi", "ϕ", "phi" },
        { @"\varphi", "φ", "phi" }, { @"\chi", "χ", "chi" }, { @"\psi", "ψ", "psi" }, { @"\omega", "ω", "omega" },
        { @"\Gamma", "Γ", "Gamma" }, { @"\Delta", "Δ", "Delta" }, { @"\Theta", "Θ", "Theta" }, { @"\Lambda", "Λ", "Lambda" },
        { @"\Xi", "Ξ", "Xi" }, { @"\Pi", "Π", "Pi" }, { @"\Sigma", "Σ", "Sigma" }, { @"\Upsilon", "Υ", "Upsilon" },
        { @"\Phi", "Φ", "Phi" }, { @"\Psi", "Ψ", "Psi" }, { @"\Omega", "Ω", "Omega" },
        { "+", "+", "+" }, { "-", "−", "-" }, { "*", "∗", "*" }, { "/", "/", "/" }, { "=", "=", "=" }, { "<", "<", "<" }, { ">", ">", ">" },
        { "(", "(", "(" }, { ")", ")", ")" }, { "[", "[", "[" }, { "]", "]", "]" }, { "|", "|", "|" }, { "!", "!", "!" }, { ",", ",", "," },
        { ";", ";", ";" }, { ":", ":", ":" }, { ".", ".", "." }, { @"\{", "{", "{" }, { @"\}", "}", "}" },
        { @"\pm", "±", "+/-" }, { @"\times", "×", "*" }, { @"\cdot", "⋅", "*" }, { @"\ne", "≠", "!=" }, { @"\neq", "≠", "!=" },
        { @"\le", "≤", "<=" }, { @"\leq", "≤", "<=" }, { @"\ge", "≥", ">=" }, { @"\geq", "≥", ">=" }, { @"\approx", "≈", "~=" },
        { @"\sim", "∼", "~" }, { @"\propto", "∝", "proportional to" }, { @"\in", "∈", "in" }, { @"\to", "→", "->" }, { @"\mid", "∣", "|" },
        { @"\infty", "∞", "infinity" }, { @"\ldots", "…", "..." }, { @"\dots", "…", "..." }, { @"\cdots", "⋯", "..." }, { @"\sum", "∑", "sum" },
        { @"\arccos", "arccos", "arccos" }, { @"\arcsin", "arcsin", "arcsin" }, { @"\arctan", "arctan", "arctan" }, { @"\arg", "arg", "arg" },
        { @"\cos", "cos", "cos" }, { @"\cosh", "cosh", "cosh" }, { @"\cot", "cot", "cot" }, { @"\coth", "coth", "coth" }, { @"\csc", "csc", "csc" },
        { @"\deg", "deg", "deg" }, { @"\dim", "dim", "dim" }, { @"\exp", "exp", "exp" }, { @"\hom", "hom", "hom" }, { @"\ker", "ker", "ker" },
        { @"\lg", "lg", "lg" }, { @"\ln", "ln", "ln" }, { @"\log", "log", "log" }, { @"\sec", "sec", "sec" }, { @"\sin", "sin", "sin" },
        { @"\sinh", "sinh", "sinh" }, { @"\tan", "tan", "tan" }, { @"\tanh", "tanh", "tanh" }, { @"\det", "det", "det" }, { @"\gcd", "gcd", "gcd" },
        { @"\inf", "inf", "inf" }, { @"\lim", "lim", "lim" }, { @"\liminf", "lim\u2006inf", "liminf" }, { @"\limsup", "lim\u2006sup", "limsup" },
        { @"\max", "max", "max" }, { @"\min", "min", "min" }, { @"\Pr", "Pr", "Pr" }, { @"\sup", "sup", "sup" },
    };

    [Theory]
    [MemberData(nameof(Symbols))]
    public void EachSymbolHasACharacterAndAPlainForm(string tex, string character, string plain)
    {
        Assert.Equal(character, Html(tex).Value);
        Assert.Equal(plain, new Equation(tex).ToString());
    }

    [Theory]
    [InlineData(@"y_i = \beta_0 + \beta_1 x_i + \varepsilon_i", @"y_{i} = \beta_{0} + \beta_{1} x_{i} + \varepsilon_{i}", "y[i] = beta[0] + beta[1] x[i] + epsilon[i]")]
    [InlineData(@"\varepsilon_i\sim\operatorname{Normal}(0,\sigma^2)", @"\varepsilon_{i} \sim \mathop{\mathrm{Normal}}(0, \sigma^{2})", "epsilon[i] ~ Normal(0, sigma^2)")]
    [InlineData(@"\frac{1}{n} \sum_{i=1}^n (x_i - \mu)^2", @"\frac{1}{n} \sum_{i = 1}^{n} (x_{i} - \mu)^{2}", "(1 / n) sum[i = 1 to n] (x[i] - mu)^2")]
    [InlineData(@"\sum_i x_i + \sum^n x + \sum x", @"\sum_{i} x_{i} + \sum^{n} x + \sum x", "sum[i] x[i] + sum[to n] x + sum x")]
    [InlineData(@"\sqrt{x} \sqrt[3]{x} \sqrt[n+1]{x^2}", @"\sqrt{x} \sqrt[{3}]{x} \sqrt[{n + 1}]{x^{2}}", "sqrt(x) x^(1 / 3) (x^2)^(1 / (n + 1))")]
    [InlineData(@"e^{-\frac{1}{2} x^2}", @"e^{-\frac{1}{2} x^{2}}", "e^(-(1 / 2) x^2)")]
    [InlineData(@"\frac{a+b}{c^2} = \frac{\frac{a}{b}}{c}, \frac{x_i}{\sqrt{n}}", @"\frac{a + b}{c^{2}} = \frac{\frac{a}{b}}{c}, \frac{x_{i}}{\sqrt{n}}", "(a + b) / c^2 = (a / b) / c, x[i] / sqrt(n)")]
    [InlineData(@"a \frac{b}{c} + (\frac{b}{c}) + \frac{(a)(b)}{(a+b)}", @"a \frac{b}{c} + (\frac{b}{c}) + \frac{(a)(b)}{(a + b)}", "a (b / c) + (b / c) + ((a)(b)) / (a + b)")]
    [InlineData(@"-x + (-y) * -z - 1 \pm 2", @"-x + (-y) \ast -z - 1 \pm 2", "-x + (-y) * -z - 1 +/- 2")]
    [InlineData(@"x^+ x^- x^* x^{-1} x_{-1}", @"x^{+} x^{-} x^{\ast} x^{-1} x_{-1}", "x^+ x^- x^* x^(-1) x[-1]")]
    [InlineData(@"\log x + \log(x) + 2\log_2 x + \sin^2\theta", @"\log x + \log(x) + 2 \log_{2} x + \sin^{2} \theta", "log x + log(x) + 2 log[2] x + sin^2 theta")]
    [InlineData(@"\max_{i}|x_i|\le\lim_{n\to\infty}|a|b", @"\max_{i} \vert x_{i}\vert \le \lim_{n \to \infty} \vert a\vert b", "max[i] |x[i]| <= lim[n -> infinity] |a|b")]
    [InlineData(@"x_{i1} y_{ij} z_{i,j}^{(k)} w_{ab c}^{T} v_{\alpha x}", @"x_{i1} y_{ij} z_{i, j}^{(k)} w_{abc}^{T} v_{\alpha x}", "x[i1] y[ij] z[i, j]^(k) w[abc]^T v[alpha x]")]
    [InlineData(@"x^2(a+b) + f(x) + a(b)c", @"x^{2} (a + b) + f(x) + a(b) c", "x^2 (a + b) + f(x) + a(b) c")]
    [InlineData(@"\{x_1,\ldots,x_n\} \in [0,1]", @"\lbrace x_{1}, \ldots, x_{n}\rbrace \in \lbrack0, 1\rbrack", "{x[1], ..., x[n]} in [0, 1]")]
    [InlineData(@"[x] \pm|y|", @"\lbrack x\rbrack \pm \vert y\vert", "[x] +/- |y|")]
    [InlineData(@"1{,}5 + .5x + 3.14 + 1,5.", "1{,}5 + .5 x + 3.14 + 1, 5.", "1,5 + .5 x + 3.14 + 1, 5.")]
    [InlineData(@"{x} {a+b}c {x_i}^2 a{-}b n!/2", @"x {a + b} c x_{i}^{2} a {-} b n!/2", "x a + b c x[i]^2 a -b n!/2")]
    [InlineData(@"\text{mass} = 2 \text{ if } x, \text{a b}^2 \text{w}_i", @"\text{mass} = 2 \text{ if } x, {\text{a b}}^{2} {\text{w}}_ {i}", "mass = 2 if x, (a b)^2 w[i]")]
    [InlineData("\\text{ a\n\tb }", @"\text{ a  b }", " a  b ")]
    public void EachFormHasTeXForMarkdownAndPlainText(string tex, string markdown, string plain)
    {
        Assert.Equal(markdown, Markdown(tex));
        Assert.Equal(plain, new Equation(tex).ToString());
        Assert.Equal(tex, new Equation(tex).Tex);
    }

    // Chromium and Firefox showed these forms as MathJax shows the TeX.
    [Theory]
    [InlineData("x_i^2", "<msubsup><mi>x</mi><mi>i</mi><mn>2</mn></msubsup>")]
    [InlineData("x_{i+1}", "<msub><mi>x</mi><mrow><mi>i</mi><mo>+</mo><mn>1</mn></mrow></msub>")]
    [InlineData(@"\text{a b}^{-1}", """<msup><mtext>a b</mtext><mrow><mo form="prefix">−</mo><mn>1</mn></mrow></msup>""")]
    [InlineData(@"\sum_{i}^n x", "<munderover><mo>∑</mo><mi>i</mi><mi>n</mi></munderover><mi>x</mi>")]
    [InlineData(@"\max_i^2 x", """<munderover><mo movablelimits="true" lspace="0" rspace="0">max</mo><mi>i</mi><mn>2</mn></munderover><mspace width="0.1667em"/><mi>x</mi>""")]
    [InlineData(@"\frac{a}{b+c}", "<mfrac><mi>a</mi><mrow><mi>b</mi><mo>+</mo><mi>c</mi></mrow></mfrac>")]
    [InlineData(@"\sqrt{a b}", "<msqrt><mi>a</mi><mi>b</mi></msqrt>")]
    [InlineData(@"\sqrt[3]{a b}", "<mroot><mrow><mi>a</mi><mi>b</mi></mrow><mn>3</mn></mroot>")]
    [InlineData(@"2 \log (x)", """<mn>2</mn><mspace width="0.1667em"/><mi>log</mi><mo form="prefix" stretchy="false">(</mo><mi>x</mi><mo form="postfix" stretchy="false">)</mo>""")]
    [InlineData(@"\log |x|", """<mi>log</mi><mspace width="0.1667em"/><mo form="prefix" stretchy="false">|</mo><mi>x</mi><mo stretchy="false" lspace="0" rspace="0">|</mo>""")]
    [InlineData(@"\operatorname{f} \Gamma", """<mi mathvariant="normal">f</mi><mspace width="0.1667em"/><mi mathvariant="normal">Γ</mi>""")]
    [InlineData(@"a < b : c.", """<mi>a</mi><mo>&lt;</mo><mi>b</mi><mo stretchy="false" lspace="0.2778em" rspace="0.2778em">:</mo><mi>c</mi><mo lspace="0" rspace="0">.</mo>""")]
    [InlineData(@"\text{  a \& b }", "<mtext>\u00A0\u00A0a &amp; b\u00A0</mtext>")]
    [InlineData(@"x_{\text{ }}", "<msub><mi>x</mi><mtext>\u00A0</mtext></msub>")]
    public void EachFormHasMathML(string tex, string expected) => Assert.Equal($"<math>{expected}</math>", new Equation(tex).ToHtml(Encoding.UTF8, isBlock: false));

    [Theory]
    [InlineData(@"\foo", @"An equation cannot have the command \foo at position 1.")]
    [InlineData(@"y = \hat{x}", @"An equation cannot have the command \hat at position 5.")]
    [InlineData(@"\frac{a}{\left(b\right)}", @"An equation cannot have the command \left at position 10.")]
    [InlineData(@"\Log x", @"An equation cannot have the command \Log at position 1.")]
    [InlineData(@"\logx", @"An equation cannot have the command \logx at position 1.")]
    [InlineData(@"a \\ b", @"An equation cannot have the command \\ at position 3.")]
    [InlineData(@"a \, b", @"An equation cannot have the command \, at position 3.")]
    [InlineData("a \\😀", @"An equation cannot have the command \😀 at position 3.")]
    [InlineData("a \\\u001B", @"An equation cannot have the command \\u001B at position 3.")]
    [InlineData(@"\text{a \beta}", @"An equation cannot have the command \beta at position 9.")]
    [InlineData(@"\text{a\,b}", @"An equation cannot have the command \, at position 8.")]
    [InlineData("a # b", "An equation cannot have the character '#' at position 3.")]
    [InlineData("$x$", "An equation cannot have the character '$' at position 1.")]
    [InlineData("a & b", "An equation cannot have the character '&' at position 3.")]
    [InlineData("a % b", "An equation cannot have the character '%' at position 3.")]
    [InlineData("a~b", "An equation cannot have the character '~' at position 2.")]
    [InlineData("x'", "An equation cannot have the character ''' at position 2.")]
    [InlineData("β", "An equation cannot have the character 'β' at position 1.")]
    [InlineData("1😀", "An equation cannot have the character '😀' at position 2.")]
    [InlineData("a\u202Eb", @"An equation cannot have the character '\u202E' at position 2.")]
    [InlineData(@"\operatorname{a b}", "An equation cannot have the character ' ' at position 16.")]
    [InlineData(@"\text{a^b}", "An equation cannot have the character '^' at position 8.")]
    [InlineData(@"\text{hours_slept}", @"The character '_' at position 12 needs a backslash before it, because it is in \text.")]
    [InlineData(@"\text{{a}}", @"The character '{' at position 7 needs a backslash before it, because it is in \text.")]
    [InlineData("a}", "The '}' at position 2 has no start.")]
    [InlineData("a_{b", "The '{' at position 3 has no end.")]
    [InlineData(@"\sqrt[3{x}", "The '[' at position 6 has no end.")]
    [InlineData(@"\text{a", "The '{' at position 6 has no end.")]
    [InlineData(@"\operatorname{a", "The '{' at position 14 has no end.")]
    [InlineData(@"\operatorname{}", "Nothing is between the '{' at position 14 and its end.")]
    [InlineData("a_{ }", "Nothing is between the '{' at position 3 and its end.")]
    [InlineData(@"\", @"The '\' at position 1 has no command after it.")]
    [InlineData(@"\text{a\", @"The '\' at position 8 has no command after it.")]
    [InlineData(@"\frac12", @"The command \frac at position 1 needs braces around what it applies to.")]
    [InlineData(@"\frac{1}", @"The command \frac at position 1 needs braces around what it applies to.")]
    [InlineData(@"\sqrt x", @"The command \sqrt at position 1 needs braces around what it applies to.")]
    [InlineData("x^10", "The '^' at position 2 needs braces around what it applies to.")]
    [InlineData(@"x_\frac{a}{b}", "The '_' at position 2 needs braces around what it applies to.")]
    [InlineData("_i", "Nothing comes before the '_' at position 1.")]
    [InlineData("a {^2}", "Nothing comes before the '^' at position 4.")]
    [InlineData("a^", "Nothing comes after the '^' at position 2.")]
    [InlineData("a_^2", "Nothing comes after the '_' at position 2.")]
    [InlineData("{a_}", "Nothing comes after the '_' at position 3.")]
    [InlineData("a_1^2_3", "The '_' at position 6 is the second one for the same symbol.")]
    [InlineData("{x^2}^3", "The '^' at position 6 is the second one for the same symbol.")]
    [InlineData("{a+b}^2", "The '^' at position 6 applies to more than one symbol. Put parentheses around them, because braces do not show.")]
    [InlineData("", "The equation is empty.")]
    [InlineData(" \n", "The equation is empty.")]
    [InlineData(@"\text{ }", "The equation is empty.")]
    public void AnythingElseIsAnErrorThatSaysWhatAndWhere(string equation, string message)
    {
        var expected = $"{message} (Parameter 'tex')";
        Assert.Equal(expected, Assert.Throws<ArgumentException>("tex", () => RichText.Equation(equation)).Message);
        Assert.Equal(expected, Assert.Throws<ArgumentException>("tex", () => new EquationBlock(equation)).Message);
    }

    [Fact]
    public void AMissingEquationOrNameIsRefused()
    {
        Assert.Throws<ArgumentNullException>("tex", () => RichText.Equation(null!));
        Assert.Throws<ArgumentNullException>("tex", () => new EquationBlock(null!));
        Assert.Throws<ArgumentNullException>("text", () => Equation.Text(null!));
    }

    [Theory]
    [InlineData("{", "}")]
    [InlineData("x_{", "}")]
    [InlineData(@"\sqrt[", "]{x}")]
    [InlineData(@"\frac{a}{", "}")]
    public void AnEquationHasAMostDepth(string start, string end)
    {
        Assert.Contains("x", new Equation(Nested(31)).ToString(), StringComparison.Ordinal);
        Assert.Contains("is more than 32 levels deep.", Assert.Throws<ArgumentException>("tex", () => new Equation(Nested(32))).Message, StringComparison.Ordinal);

        // Without the limit, this would fill the stack and end the process.
        Assert.Throws<ArgumentException>("tex", () => new Equation(Nested(100_000)));

        string Nested(int levels) => string.Concat(Enumerable.Repeat(start, levels)) + "x" + string.Concat(Enumerable.Repeat(end, levels));
    }

    [Theory]
    [InlineData("hours_slept", @"\text{hours\_slept}", @"\text{hours}\underline{\phantom{n}}\text{slept}")]
    [InlineData(@"$5 & 50% #1 {a}", @"\text{\$5 \& 50\% \#1 \{a\}}", @"{\not S}\text{5 }{\wedge}\text{ 50}{{}^{\circ}/_ {\circ}}\text{ }{\sharp}\text{1 }{\lbrace}\text{a}{\rbrace}")]
    [InlineData(@"\beta", @"\text{\textbackslash{}beta}", @"{\backslash}\text{beta}")]
    [InlineData("a~b^c`d", @"\text{a\textasciitilde{}b\textasciicircum{}c`d}", @"\text{a}{\sim}\text{b}\hat{\phantom{n}}\text{c}\grave{\phantom{n}}\text{d}")]
    [InlineData("a|b*c", "\\text{a|b*c}", @"\text{a}{\vert}\text{b}{\ast}\text{c}")]
    [InlineData("<b>[x](y)", "\\text{<b>[x](y)}", @"{ <}\text{b}{ >}{\lbrack}\text{x}{\rbrack}\text{(y)}")]
    [InlineData("WWW.a.b http://c @d", "\\text{WWW.a.b http://c @d}", @"\text{WWW}\text{.a.b http}{:}\text{//c }{@}\text{d}")]
    [InlineData("a\nb\u001B", @"\text{a\textbackslash{}nb\textbackslash{}u001B}", @"\text{a}{\backslash}\text{nb}{\backslash}\text{u001B}")]
    [InlineData("", @"\text{}", @"\text{}")]
    public void ANameFromDataIsOnlyText(string name, string tex, string markdown)
    {
        Assert.Equal(tex, Equation.Text(name));
        Assert.Equal($"x_{{{markdown}}}", Markdown($"x_{{{Equation.Text(name)}}}"));
        Assert.Equal($"x[{DisplayText.Escape(name)}]", new Equation($"x_{{{Equation.Text(name)}}}").ToString());
    }

    /// <summary>
    /// The test takes the TeX of each name apart. Whatever is left would be TeX that the name added. A browser and MathJax read
    /// the output in the same way, so this also shows that each name keeps all its characters.
    /// </summary>
    [Fact]
    public void NoNameCanAddTeXOrHtml()
    {
        var random = new Random(1767);
        for (var count = 0; count < 20_000; count++)
        {
            var name = HostileText.Next(random);
            var shown = DisplayText.Escape(name);
            var tex = $"x_{{a {Equation.Text(name)}}}^2";

            var markdown = Markdown(tex);
            Assert.StartsWith("x_{a ", markdown, StringComparison.Ordinal);
            Assert.EndsWith("}^{2}", markdown, StringComparison.Ordinal);
            Assert.Equal(shown, TextOf(markdown["x_{a ".Length..^"}^{2}".Length]));
            Assert.DoesNotContain(markdown, character => character is '|' or '`' or '*' or '~' || char.IsControl(character));
            Assert.DoesNotContain("{{<", markdown, StringComparison.Ordinal);
            Assert.DoesNotContain("select", markdown, StringComparison.OrdinalIgnoreCase);

            // An XML reader drops nothing from the text, and fails if a name has added part of an element.
            var text = Assert.Single(Html(tex).Descendants("mtext"));
            Assert.False(text.HasElements);
            Assert.Equal(shown.Replace('\u00A0', ' '), text.Value.Replace('\u00A0', ' '));
        }

        static string TextOf(string tex)
        {
            var text = new StringBuilder();
            foreach (Match piece in Piece.Matches(tex))
            {
                _ = text.Append(piece.Groups[1] is { Success: true } words ? words.Value : piece.Value switch
                {
                    @"\underline{\phantom{n}}" => "_",
                    @"{\not S}" => "$",
                    @"{{}^{\circ}/_ {\circ}}" => "%",
                    @"{\wedge}" => "&",
                    @"{\sharp}" => "#",
                    @"{\lbrack}" => "[",
                    @"{\rbrack}" => "]",
                    @"{\lbrace}" => "{",
                    @"{\rbrace}" => "}",
                    @"{\backslash}" => "\\",
                    @"{\sim}" => "~",
                    @"\hat{\phantom{n}}" => "^",
                    @"\grave{\phantom{n}}" => "`",
                    @"{\vert}" => "|",
                    @"{\ast}" => "*",
                    var sign => sign[^2..^1],
                });
            }

            Assert.Equal(tex.Length, Piece.Matches(tex).Sum(piece => piece.Length));
            return text.ToString();
        }
    }

    /// <summary>
    /// Each reader knows other commands, and Pandoc shows the TeX of a whole equation if it does not know one. These were tried in
    /// MathJax 3 and 4, KaTeX 0.19 and LuaLaTeX, and in Pandoc 3.10 to Word, Typst and MathML. Try a new one in each of them too.
    /// </summary>
    [Fact]
    public void EachSignOfANameIsACommandThatWasTriedInEveryReader()
    {
        var name = string.Concat(Enumerable.Range(' ', '~' - ' ' + 1).Select(character => (char)character));
        string[] commands = [.. Regex.Matches(Markdown(Equation.Text(name)), @"\\[A-Za-z]+").Select(command => command.Value).Distinct().Order(StringComparer.Ordinal)];

        Assert.Equal(
            [
                @"\ast", @"\backslash", @"\circ", @"\grave", @"\hat", @"\lbrace", @"\lbrack", @"\not", @"\phantom", @"\rbrace", @"\rbrack",
                @"\sharp", @"\sim", @"\text", @"\underline", @"\vert", @"\wedge",
            ],
            commands);
    }

    /// <summary>Quarto takes these signs for a shortcode anywhere in a page. See <see cref="MarkdownText.HasShortcode"/>.</summary>
    [Fact]
    public void NoEquationStartsAShortcode() => Assert.Equal("x_{ {<} a}", Markdown("x_{{<} a}"));

    [Fact]
    public void AnEncodingWithoutTheCharactersGivesReferencesInHtmlAndEscapesInText()
    {
        var equation = new Equation(@"\beta - \text{é東}");

        Assert.Equal("<math><mi>&#x3B2;</mi><mo>&#x2212;</mo><mtext>&#xE9;&#x6771;</mtext></math>", equation.ToHtml(Encoding.ASCII, isBlock: false));
        Assert.Equal(@"\beta - \text{??}", equation.ToMarkdown(Encoding.ASCII));
        var strict = Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        Assert.Equal(@"\beta - {\backslash}\text{u00E9}{\backslash}\text{u6771}", equation.ToMarkdown(strict));
    }

    /// <summary>
    /// One piece of text in TeX: words that hold nothing with a meaning, or one sign. In <c>{ &lt;}</c> the space is not part of it.
    /// </summary>
    [GeneratedRegex(@"\G(?:\\text\{([^\\{}$%&#_^~`|*<>\[\]:@]*)\}|\{\\(?:not S|wedge|sharp|lbrack|rbrack|lbrace|rbrace|backslash|sim|vert|ast)\}|\\(?:underline|hat|grave)\{\\phantom\{n\}\}|\{ [<>]\}|\{[:@]\}"
        + @"|\{\{\}\^\{\\circ\}/_ \{\\circ\}\})")]
    private static partial Regex Piece { get; }

    private static string Markdown(string tex)
    {
        var markdown = new Equation(tex).ToMarkdown(Encoding.UTF8);

        // GitHub removes a backslash before a sign, and two subscripts with punctuation on both sides would become italic text.
        Assert.DoesNotMatch(@"\\[^A-Za-z]|[^A-Za-z0-9]_[^ ]", markdown);
        return markdown;
    }

    private static XElement Html(string tex) => XElement.Parse(new Equation(tex).ToHtml(Encoding.UTF8, isBlock: false), LoadOptions.PreserveWhitespace);
}
