// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Reflection;

namespace Axiotypic.Numerics;

/// <summary>
/// Pins the contract shared by every allocating element-wise member of <see cref="SeriesPrimitives"/>:
/// the values, the name carried to the result, the categories and value labels dropped, a result
/// that does not share memory with an operand, an empty result for empty input, and the exceptions
/// for a null series and for operands of different lengths.
/// </summary>
/// <remarks>
/// A case is keyed <c>Member(parameter kinds)|element type</c>.
/// <see cref="EveryAllocatingMember_HasADoubleCaseAndAnotherElementType"/> compares the keys with
/// the public methods of <see cref="SeriesPrimitives"/> that return a series, so a member added
/// without a case fails the build of this table rather than going untested.
/// </remarks>
public sealed class SeriesElementwiseContractCoverageTests
{
    private const string SourceName = "source";
    private const string RightName = "right";

    private static readonly Dictionary<string, Action> s_cases = BuildCases();

    public static TheoryData<string> CaseNames => [.. s_cases.Keys];

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Member_HonorsTheElementwiseContract(string caseName)
    {
        s_cases[caseName]();
    }

    [Fact]
    public void EveryAllocatingMember_HasADoubleCaseAndAnotherElementType()
    {
        var members = typeof(SeriesPrimitives)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.ReturnType.IsGenericType && m.ReturnType.GetGenericTypeDefinition() == typeof(Series<>))
            .Select(Describe)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var covered = s_cases.Keys
            .Select(key => key[..key.IndexOf('|', StringComparison.Ordinal)])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(members, covered);

        foreach (var member in members)
        {
            Assert.Contains($"{member}|double", s_cases.Keys);
            Assert.True(
                s_cases.Keys.Count(key => key.StartsWith(member + "|", StringComparison.Ordinal)) >= 2,
                $"{member} is tested for one element type only.");
        }
    }

    private static string Describe(MethodInfo method)
    {
        var parameters = method.GetParameters().Select(p =>
            p.ParameterType.IsGenericParameter
                ? "scalar"
                : p.ParameterType.IsGenericType && p.ParameterType.GetGenericTypeDefinition() == typeof(IReadOnlySeries<>)
                    ? "series"
                    : p.ParameterType.Name);

        // An overload that names its result type has the same parameters as the one that does not.
        var result = method.GetGenericArguments().Any(t => t.Name == "TResult") ? "<TResult>" : "";

        return $"{method.Name}{result}({string.Join(',', parameters)})";
    }

    private static Dictionary<string, Action> BuildCases()
    {
        var cases = new Dictionary<string, Action>(StringComparer.Ordinal);

        AddNumberCases<double>(cases, "double", 1e-12);
        AddNumberCases<float>(cases, "float", 1e-5);
        AddNumberCases<int>(cases, "int", 0);

        AddFloatingPointCases<double>(cases, "double", 1e-12);
        AddFloatingPointCases<float>(cases, "float", 1e-5);

        AddRowCases<double>(cases, "double", 1e-12);
        AddRowCases<float>(cases, "float", 1e-5);

        AddCategoryCodeCases<double>(cases, "double");
        AddCategoryCodeCases<int>(cases, "int");

        return cases;
    }

    // Members that compare a row with earlier ones, so the first rows are missing.
    private static void AddRowCases<T>(Dictionary<string, Action> cases, string type, double tolerance)
        where T : struct, IFloatingPointIeee754<T>
    {
        var x = Reals<T>(-2.5, -1.0, 0.5, 4.0, 3.75, 8.0, 7.5);
        var y = Reals<T>(1.0, 3.0, 2.0, 2.5, -4.0, 6.0, 0.5);
        var close = Close<T>(tolerance);
        var closeDouble = Close<double>(1e-12);

        // Each member has an overload that names the result type, here double. The values are exact in both types.
        void Unary(
            string member,
            Func<IReadOnlySeries<T>, Series<T>> operation,
            Func<IReadOnlySeries<T>, Series<double>> toDouble,
            int rows,
            Func<double, double, double> expected)
        {
            double[] Expected(T[] values) => [.. values.Select((v, i) =>
                i < rows ? double.NaN : expected(double.CreateChecked(v), double.CreateChecked(values[i - rows])))];

            cases.Add($"{member}(series,Int32)|{type}", () => VerifyUnary(
                operation, values => Reals<T>(Expected(values)), x, close));
            cases.Add($"{member}<TResult>(series,Int32)|{type}", () => VerifyUnary(
                toDouble, Expected, x, closeDouble));
        }

        // The rolling statistics share no code with these definitions for a window of two.
        Unary("Lag", s => s.Lag(2), s => s.Lag<T, double>(2), 2, (_, earlier) => earlier);
        Unary("Difference", s => s.Difference(2), s => s.Difference<T, double>(2), 2, (v, earlier) => v - earlier);
        Unary(
            "RelativeChange",
            s => s.RelativeChange(2),
            s => s.RelativeChange<T, double>(2),
            2,
            (v, earlier) => (v - earlier) / earlier);
        Unary(
            "RollingVariance",
            s => s.RollingVariance(2),
            s => s.RollingVariance<T, double>(2),
            1,
            (v, earlier) => 0.5 * (v - earlier) * (v - earlier));

        // Two points lie on a line, so their correlation is the sign of its slope.
        static double[] Slopes(T[] a, T[] b) => [.. a.Select((v, i) =>
            i == 0 ? double.NaN : T.Sign((v - a[i - 1]) * (b[i] - b[i - 1])))];

        cases.Add($"RollingCorrelation(series,series,Int32)|{type}", () => VerifyBinary(
            (a, b) => a.RollingCorrelation(b, 2), (a, b) => Reals<T>(Slopes(a, b)), x, y, close));
        cases.Add($"RollingCorrelation<TResult>(series,series,Int32)|{type}", () => VerifyBinary(
            (a, b) => a.RollingCorrelation<T, T, double>(b, 2), Slopes, x, y, closeDouble));
    }

    // CategoryCodes needs ordered categories, which the shared checks do not give a series.
    private static void AddCategoryCodeCases<T>(Dictionary<string, Action> cases, string type)
        where T : struct, INumber<T>
    {
        // Not in numeric order, so a code is a position in the set and not a sorted rank.
        var order = Values<T>(5, -3, 20, 0);
        var x = Values<T>(0, 5, 5, -3, 20, 0, -3, 5, 20, 0);
        NaInt<int>[] expected = [3, 0, 0, 1, 2, 3, 1, 0, 2, 3];
        static bool Same(NaInt<int> want, NaInt<int> actual) => want.Equals(actual);

        cases.Add($"CategoryCodes(series)|{type}", () =>
        {
            // A mutable series.
            var source = new Series<T>(
                (T[])x.Clone(),
                SourceName,
                CategorySet.CreateOrdered<T>(order),
                new ValueLabelCollection<T> { { x[0], "first" } });
            var result = source.CategoryCodes();
            AssertValues(expected, result, Same);
            AssertNamedAndUndecorated(SourceName, result);
            AssertIndependent(result, source.AsSpan(), x);

            // A read-only series.
            var readOnlyStorage = (T[])x.Clone();
            var readOnly = new ReadOnlySeries<T>(
                readOnlyStorage,
                SourceName,
                ReadOnlyCategorySet.CreateOrdered<T>(order),
                new ReadOnlyValueLabelCollection<T>([new ValueLabel<T>(x[0], "first")]));
            var fromReadOnly = readOnly.CategoryCodes();
            AssertValues(expected, fromReadOnly, Same);
            AssertNamedAndUndecorated(SourceName, fromReadOnly);
            AssertIndependent(fromReadOnly, readOnlyStorage, x);

            // An unnamed series gives an unnamed result.
            var unnamed = new Series<T>((T[])x.Clone(), null, CategorySet.CreateOrdered<T>(order));
            Assert.Null(unnamed.CategoryCodes().Name);

            // An empty series gives an empty series, which still carries the name.
            var empty = new Series<T>([], "empty", CategorySet.CreateOrdered<T>(order)).CategoryCodes();
            Assert.True(empty.IsEmpty);
            Assert.Equal("empty", empty.Name);

            _ = Assert.Throws<ArgumentNullException>(() => SeriesPrimitives.CategoryCodes<T>(null!));
        });
    }

    // Members constrained to INumber<T> or looser: tested for double, float and int.
    private static void AddNumberCases<T>(Dictionary<string, Action> cases, string type, double tolerance)
        where T : struct, INumber<T>
    {
        // Ten elements, so a vectorized kernel runs its vector path and its remainder.
        // Element by element x is less than, equal to and greater than y, and y has no zero.
        var x = Values<T>(-7, -3, -1, 0, 2, 4, 5, 8, 12, 20);
        var y = Values<T>(3, -3, 2, 5, 2, -4, 7, 8, -1, 10);
        var scalar = T.CreateChecked(4);
        var min = T.CreateChecked(-2);
        var max = T.CreateChecked(6);
        var negative = T.CreateChecked(-3);
        var close = Close<T>(tolerance);
        static bool Same(bool expected, bool actual) => expected == actual;
        static bool SameInt(int expected, int actual) => expected == actual;

        void Unary(string member, Func<IReadOnlySeries<T>, Series<T>> operation, Func<T, T> expected)
        {
            cases.Add($"{member}|{type}", () => VerifyUnary(operation, Each(expected), x, close));
        }

        void Binary(string member, Func<IReadOnlySeries<T>, IReadOnlySeries<T>, Series<T>> operation, Func<T, T, T> expected)
        {
            cases.Add($"{member}|{type}", () => VerifyBinary(operation, Zip(expected), x, y, close));
        }

        void Test(string member, Func<IReadOnlySeries<T>, Series<bool>> operation, Func<T, bool> expected)
        {
            cases.Add($"{member}|{type}", () => VerifyUnary(operation, Each(expected), x, Same));
        }

        void TestBinary(string member, Func<IReadOnlySeries<T>, IReadOnlySeries<T>, Series<bool>> operation, Func<T, T, bool> expected)
        {
            cases.Add($"{member}|{type}", () => VerifyBinary(operation, Zip(expected), x, y, Same));
        }

        Unary("Abs(series)", s => s.Abs(), v => v < T.Zero ? T.Zero - v : v);
        Unary("Negate(series)", s => s.Negate(), v => T.Zero - v);

        Binary("Add(series,series)", (a, b) => a.Add(b), (a, b) => a + b);
        Unary("Add(series,scalar)", s => s.Add(scalar), v => v + scalar);
        Binary("Subtract(series,series)", (a, b) => a.Subtract(b), (a, b) => a - b);
        Unary("Subtract(series,scalar)", s => s.Subtract(scalar), v => v - scalar);
        Binary("Multiply(series,series)", (a, b) => a.Multiply(b), (a, b) => a * b);
        Unary("Multiply(series,scalar)", s => s.Multiply(scalar), v => v * scalar);
        Binary("Divide(series,series)", (a, b) => a.Divide(b), (a, b) => a / b);
        Unary("Divide(series,scalar)", s => s.Divide(scalar), v => v / scalar);

        Unary("Clamp(series,scalar,scalar)", s => s.Clamp(min, max), v => v < min ? min : v > max ? max : v);

        Unary("CopySign(series,scalar)", s => s.CopySign(negative), v => v > T.Zero ? T.Zero - v : v);
        Binary(
            "CopySign(series,series)",
            (a, b) => a.CopySign(b),
            (v, sign) =>
            {
                var magnitude = v < T.Zero ? T.Zero - v : v;
                return sign < T.Zero ? T.Zero - magnitude : magnitude;
            });

        cases.Add(
            $"Sign(series)|{type}",
            () => VerifyUnary(s => s.Sign(), Each<T, int>(v => v > T.Zero ? 1 : v < T.Zero ? -1 : 0), x, SameInt));

        TestBinary("GreaterThan(series,series)", (a, b) => a.GreaterThan(b), (a, b) => a > b);
        Test("GreaterThan(series,scalar)", s => s.GreaterThan(scalar), v => v > scalar);
        Test("GreaterThan(scalar,series)", s => scalar.GreaterThan(s), v => scalar > v);

        TestBinary("GreaterThanOrEqual(series,series)", (a, b) => a.GreaterThanOrEqual(b), (a, b) => a >= b);
        Test("GreaterThanOrEqual(series,scalar)", s => s.GreaterThanOrEqual(scalar), v => v >= scalar);
        Test("GreaterThanOrEqual(scalar,series)", s => scalar.GreaterThanOrEqual(s), v => scalar >= v);

        TestBinary("LessThan(series,series)", (a, b) => a.LessThan(b), (a, b) => a < b);
        Test("LessThan(series,scalar)", s => s.LessThan(scalar), v => v < scalar);
        Test("LessThan(scalar,series)", s => scalar.LessThan(s), v => scalar < v);

        TestBinary("LessThanOrEqual(series,series)", (a, b) => a.LessThanOrEqual(b), (a, b) => a <= b);
        Test("LessThanOrEqual(series,scalar)", s => s.LessThanOrEqual(scalar), v => v <= scalar);
        Test("LessThanOrEqual(scalar,series)", s => scalar.LessThanOrEqual(s), v => scalar <= v);

        TestBinary("Equals(series,series)", (a, b) => SeriesPrimitives.Equals(a, b), (a, b) => a == b);
        Test("Equals(series,scalar)", s => SeriesPrimitives.Equals(s, scalar), v => v == scalar);
    }

    // Members that need a floating-point type: tested for double and float against the scalar
    // functions of the type, which do not share code with the vectorized kernels.
    private static void AddFloatingPointCases<T>(Dictionary<string, Action> cases, string type, double tolerance)
        where T : struct, IFloatingPointIeee754<T>
    {
        var general = Reals<T>(-2.5, -1.0, -0.5, 0.0, 0.25, 0.5, 1.5, 2.5, 3.75);
        var positive = Reals<T>(0.125, 0.5, 1.0, 2.0, 2.75, 10.0, 100.0, 1024.0, 12345.5);
        var unit = Reals<T>(-1.0, -0.75, -0.5, -0.125, 0.0, 0.125, 0.5, 0.75, 1.0);
        var openUnit = Reals<T>(-0.875, -0.75, -0.5, -0.125, 0.0, 0.125, 0.5, 0.75, 0.875);
        var oneOrMore = Reals<T>(1.0, 1.5, 2.0, 3.0, 5.0, 10.0, 50.0, 100.0, 1000.0);
        var exponent = T.CreateChecked(2.5);
        var straightAngle = T.CreateChecked(180);
        var close = Close<T>(tolerance);

        void Unary(string member, Func<IReadOnlySeries<T>, Series<T>> operation, Func<T, T> expected, T[] input)
        {
            cases.Add($"{member}|{type}", () => VerifyUnary(operation, Each(expected), input, close));
        }

        cases.Add(
            $"Sigmoid(series)|{type}",
            () => VerifyUnary(
                s => s.Sigmoid(),
                Each<T, T>(v => T.One / (T.One + T.Exp(-v))),
                general,
                close));
        cases.Add(
            $"SoftMax(series)|{type}",
            () => VerifyUnary(
                s => s.SoftMax(),
                values =>
                {
                    var total = T.Zero;
                    foreach (var value in values)
                    {
                        total += T.Exp(value);
                    }

                    return [.. values.Select(v => T.Exp(v) / total)];
                },
                general,
                close));

        cases.Add(
            $"Pow(series,series)|{type}",
            () => VerifyBinary((a, b) => a.Pow(b), Zip<T, T>(T.Pow), positive, general, close));
        Unary("Pow(series,scalar)", s => s.Pow(exponent), v => T.Pow(v, exponent), positive);

        Unary("Sqrt(series)", s => s.Sqrt(), T.Sqrt, positive);
        Unary("Cbrt(series)", s => s.Cbrt(), T.Cbrt, general);
        Unary("Exp(series)", s => s.Exp(), T.Exp, general);
        Unary("Log(series)", s => s.Log(), T.Log, positive);
        Unary("Log2(series)", s => s.Log2(), T.Log2, positive);
        Unary("Log10(series)", s => s.Log10(), T.Log10, positive);

        Unary("Floor(series)", s => s.Floor(), T.Floor, general);
        Unary("Ceiling(series)", s => s.Ceiling(), T.Ceiling, general);
        Unary("Round(series)", s => s.Round(), T.Round, general);
        Unary("Truncate(series)", s => s.Truncate(), T.Truncate, general);

        Unary("DegreesToRadians(series)", s => s.DegreesToRadians(), v => v * T.Pi / straightAngle, general);
        Unary("RadiansToDegrees(series)", s => s.RadiansToDegrees(), v => v * straightAngle / T.Pi, general);

        Unary("Sin(series)", s => s.Sin(), T.Sin, general);
        Unary("Cos(series)", s => s.Cos(), T.Cos, general);
        Unary("Tan(series)", s => s.Tan(), T.Tan, general);
        Unary("Asin(series)", s => s.Asin(), T.Asin, unit);
        Unary("Acos(series)", s => s.Acos(), T.Acos, unit);
        Unary("Atan(series)", s => s.Atan(), T.Atan, general);

        Unary("Sinh(series)", s => s.Sinh(), T.Sinh, general);
        Unary("Cosh(series)", s => s.Cosh(), T.Cosh, general);
        Unary("Tanh(series)", s => s.Tanh(), T.Tanh, general);
        Unary("Asinh(series)", s => s.Asinh(), T.Asinh, general);
        Unary("Acosh(series)", s => s.Acosh(), T.Acosh, oneOrMore);
        Unary("Atanh(series)", s => s.Atanh(), T.Atanh, openUnit);
    }

    private static T[] Values<T>(params int[] values)
        where T : struct, INumber<T>
    {
        return [.. values.Select(T.CreateChecked)];
    }

    private static T[] Reals<T>(params double[] values)
        where T : struct, INumber<T>
    {
        return [.. values.Select(T.CreateChecked)];
    }

    private static Func<T[], TOut[]> Each<T, TOut>(Func<T, TOut> expected)
    {
        return values => [.. values.Select(expected)];
    }

    private static Func<T[], T[], TOut[]> Zip<T, TOut>(Func<T, T, TOut> expected)
    {
        return (x, y) => [.. x.Zip(y, expected)];
    }

    private static Func<T, T, bool> Close<T>(double tolerance)
        where T : struct, INumber<T>
    {
        return (expected, actual) =>
        {
            if (T.IsNaN(expected) || T.IsNaN(actual))
            {
                return T.IsNaN(expected) && T.IsNaN(actual);
            }

            if (expected == actual)
            {
                return true;
            }

            var e = double.CreateChecked(expected);
            var a = double.CreateChecked(actual);
            return Math.Abs(e - a) <= tolerance * Math.Max(1.0, Math.Abs(e));
        };
    }

    private static Series<T> Decorated<T>(T[] values, string? name)
        where T : struct, IEquatable<T>
    {
        var series = new Series<T>(
            (T[])values.Clone(),
            name,
            new CategorySet<T>(values.Distinct()),
            new ValueLabelCollection<T> { { values[0], "first" } });

        Assert.True(series.IsCategorical);
        Assert.True(series.HasValueLabels);
        return series;
    }

    private static void VerifyUnary<T, TOut>(
        Func<IReadOnlySeries<T>, Series<TOut>> operation,
        Func<T[], TOut[]> expected,
        T[] input,
        Func<TOut, TOut, bool> matches,
        bool emptyGivesEmpty = true)
        where T : struct, IEquatable<T>
        where TOut : struct, IEquatable<TOut>
    {
        var want = expected(input);

        // A mutable series.
        var source = Decorated(input, SourceName);
        var result = operation(source);
        AssertValues(want, result, matches);
        AssertNamedAndUndecorated(SourceName, result);
        AssertIndependent(result, source.AsSpan(), input);

        // A read-only series.
        var readOnlyStorage = (T[])input.Clone();
        var readOnly = new ReadOnlySeries<T>(
            readOnlyStorage,
            SourceName,
            new ReadOnlyCategorySet<T>(input.Distinct()),
            new ReadOnlyValueLabelCollection<T>([new ValueLabel<T>(input[0], "first")]));
        Assert.True(readOnly.IsCategorical);
        Assert.True(readOnly.HasValueLabels);
        var fromReadOnly = operation(readOnly);
        AssertValues(want, fromReadOnly, matches);
        AssertNamedAndUndecorated(SourceName, fromReadOnly);
        AssertIndependent(fromReadOnly, readOnlyStorage, input);

        // An unnamed series gives an unnamed result.
        Assert.Null(operation(new Series<T>((T[])input.Clone())).Name);

        // An empty series gives an empty series, which still carries the name.
        if (emptyGivesEmpty)
        {
            var empty = operation(new Series<T>(Array.Empty<T>(), "empty"));
            Assert.True(empty.IsEmpty);
            Assert.Equal("empty", empty.Name);
        }

        _ = Assert.Throws<ArgumentNullException>(() => operation(null!));
    }

    private static void VerifyBinary<T, TOut>(
        Func<IReadOnlySeries<T>, IReadOnlySeries<T>, Series<TOut>> operation,
        Func<T[], T[], TOut[]> expected,
        T[] x,
        T[] y,
        Func<TOut, TOut, bool> matches)
        where T : struct, IEquatable<T>
        where TOut : struct, IEquatable<TOut>
    {
        Assert.Equal(x.Length, y.Length);
        var want = expected(x, y);

        // Two mutable series: the left operand names the result.
        var left = Decorated(x, SourceName);
        var right = Decorated(y, RightName);
        var result = operation(left, right);
        AssertValues(want, result, matches);
        AssertNamedAndUndecorated(SourceName, result);
        AssertIndependent(result, left.AsSpan(), x);
        AssertIndependent(result, right.AsSpan(), y);

        // Read-only operands.
        var fromReadOnly = operation(Decorated(x, SourceName).AsReadOnly(), Decorated(y, RightName).AsReadOnly());
        AssertValues(want, fromReadOnly, matches);
        AssertNamedAndUndecorated(SourceName, fromReadOnly);

        // The name of the right operand is never used, even when the left operand has none.
        Assert.Null(operation(Decorated(x, null), Decorated(y, RightName)).Name);

        // Two empty series give an empty series.
        var empty = operation(new Series<T>(Array.Empty<T>(), "empty"), new Series<T>(Array.Empty<T>(), RightName));
        Assert.True(empty.IsEmpty);
        Assert.Equal("empty", empty.Name);

        _ = Assert.Throws<ArgumentNullException>(() => operation(null!, right));
        _ = Assert.Throws<ArgumentNullException>(() => operation(left, null!));

        T[] longerValues = [.. y, y[0]];
        var shorter = new Series<T>(y[..^1]);
        var longer = new Series<T>(longerValues);
        _ = Assert.Throws<NumericsArgumentException>(() => operation(left, shorter));
        _ = Assert.Throws<NumericsArgumentException>(() => operation(left, longer));
        _ = Assert.Throws<NumericsArgumentException>(() => operation(shorter, right));
        _ = Assert.Throws<NumericsArgumentException>(() => operation(new Series<T>(Array.Empty<T>()), right));
    }

    private static void AssertValues<TOut>(TOut[] expected, Series<TOut> actual, Func<TOut, TOut, bool> matches)
        where TOut : struct, IEquatable<TOut>
    {
        Assert.Equal(expected.Length, actual.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            Assert.True(matches(expected[i], actual[i]), $"Element {i}: expected {expected[i]}, actual {actual[i]}.");
        }
    }

    private static void AssertNamedAndUndecorated<TOut>(string name, Series<TOut> result)
        where TOut : struct, IEquatable<TOut>
    {
        Assert.Equal(name, result.Name);
        Assert.False(result.IsCategorical);
        Assert.Empty(result.Categories);
        Assert.False(result.HasValueLabels);
        Assert.Empty(result.ValueLabels);
    }

    // Proves the result has storage of its own: the two spans do not overlap, a write to the
    // operand does not show in the result, and a write to the result does not show in the operand.
    private static void AssertIndependent<T, TOut>(Series<TOut> result, Span<T> operand, T[] original)
        where T : struct, IEquatable<T>
        where TOut : struct, IEquatable<TOut>
    {
        if (result is Series<T> sameType)
        {
            Assert.False(sameType.AsSpan().Overlaps(operand));
        }

        var before = result.ToArray();
        operand.Clear();
        Assert.Equal(before, result.ToArray());

        original.CopyTo(operand);
        var kept = result.ToArray();
        result.AsSpan().Clear();
        Assert.Equal(original, operand.ToArray());

        kept.CopyTo(result.AsSpan());
    }
}
