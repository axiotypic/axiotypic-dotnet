// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Axiotypic.Causal;

// A failed parse must record a fault before returning false or null.
// Take and StartsWith can return false without a fault. Use Require for a required token.
internal sealed class DagittyReader(string text)
{
    private const int MaxDepth = 64;
    private readonly Dictionary<string, int> _indices = new(StringComparer.Ordinal);
    private readonly List<DagittyVariable> _variables = [];
    private readonly Dictionary<(int From, int To), Location> _arrows = [];
    private readonly List<DagittyNote> _notes = [];
    private DagittyFault? _fault;
    private int _offset;
    private int _line = 1;
    private int _lineStart;

    private Location Here => new(_line, _offset - _lineStart + 1);
    private char Current => _offset < text.Length ? text[_offset] : '\0';

    public bool TryRead([NotNullWhen(true)] out Dagitty? document, [NotNullWhen(false)] out DagittyFault? fault)
    {
        document = Read();
        if (document is not null)
        {
            fault = null;
            return true;
        }

        fault = _fault!;
        return false;
    }

    private Dagitty? Read()
    {
        if (text.Length > Dagitty.MaxLength)
        {
            while (_offset < Dagitty.MaxLength)
            {
                Advance();
            }

            Fail(Here, "The text exceeds 1,000,000 UTF-16 code units.");
            return null;
        }

        SkipSpace(insideBlock: false);
        if (!Take("dag", insideBlock: false))
        {
            Fail(Here, "Expected a dag block.");
            return null;
        }

        if (!Require("{") || !ReadGroups())
        {
            return null;
        }

        if (_offset != text.Length)
        {
            Fail(Here, "Unexpected text after the dag block.");
            return null;
        }

        return Build();
    }

    private bool ReadGroups()
    {
        // Suspend the enclosing chain until we know every member of its next endpoint.
        Stack<Group> parents = [];
        var group = new Group();
        while (true)
        {
            IReadOnlyCollection<int> endpoint;
            DagittyVariable? variable = null;
            if (Current == '}')
            {
                if (group.Left is not null)
                {
                    return Fail(Here, "Expected a variable or group after the arrow.");
                }

                Take("}", insideBlock: parents.Count > 0);
                if (parents.Count == 0)
                {
                    return true;
                }

                endpoint = group.Members;
                group = parents.Pop();
            }
            else if (Current == '{')
            {
                if (parents.Count == MaxDepth)
                {
                    return Fail(Here, "Groups cannot nest more than 64 levels deep.");
                }

                Take("{");
                parents.Push(group);
                group = new Group();
                continue;
            }
            else
            {
                var start = Here;
                if (!TryName(out var id))
                {
                    return false;
                }

                if (Current == '=')
                {
                    if (group.Left is not null || id != "bb")
                    {
                        return Fail(start, "Only a bounding box assignment is supported.");
                    }

                    if (!TryCoordinates(4, out _, out _, out _))
                    {
                        return false;
                    }

                    _notes.Add(new(start.Line, start.Column, "The graph bounding box was omitted."));
                    continue;
                }

                if (!TryDeclare(id, start, out var index))
                {
                    return false;
                }

                variable = _variables[index];
                endpoint = [index];
            }

            if (parents.Count > 0)
            {
                group.Members.UnionWith(endpoint);
            }

            var left = group.Left;
            if (left is null)
            {
                group.ChainHasArrow = false;
            }
            else
            {
                var arrowCount = _arrows.Count;
                if (!TryConnect(left, endpoint, group.Reverse, group.Arrow))
                {
                    return false;
                }

                group.ChainHasArrow |= _arrows.Count > arrowCount;
                group.Left = null;
            }

            if (Current == '[')
            {
                if (variable is null && left is null)
                {
                    return Fail(Here, "A group cannot have properties.");
                }

                // A bracket ends the statement. In X -> Y [pos=...] the position belongs to the arrow.
                Take("[");
                if (!ReadProperties(left is null ? variable : null, group.ChainHasArrow))
                {
                    return false;
                }
            }
            else if (StartsWith("<->") || StartsWith("--") || StartsWith("<-@") || Current == '@')
            {
                return Fail(Here, "Only directed arrows are supported.");
            }
            else
            {
                group.Arrow = Here;
                group.Reverse = Take("<-");
                if (group.Reverse || Take("->"))
                {
                    group.Left = endpoint;
                }
            }
        }
    }

    private bool TryDeclare(string id, Location start, out int index)
    {
        index = -1;
        if (!Dagitty.IsValidId(id))
        {
            return Fail(start, "Invalid or reserved variable ID.");
        }

        if (!_indices.TryGetValue(id, out index))
        {
            index = _variables.Count;
            if (index == Dagitty.MaxVariables)
            {
                return Fail(start, "The graph exceeds 10,000 variables.");
            }

            _indices.Add(id, index);
            _variables.Add(new DagittyVariable(id));
        }

        return true;
    }

    private bool TryConnect(IReadOnlyCollection<int> left, IReadOnlyCollection<int> right, bool reverse, Location arrow)
    {
        if ((long)left.Count * right.Count > Dagitty.MaxArrows - _arrows.Count)
        {
            return Fail(arrow, "The graph exceeds 100,000 arrows.");
        }

        foreach (var a in left)
        {
            foreach (var b in right)
            {
                if (a == b)
                {
                    return Fail(arrow, "A variable cannot point to itself.");
                }

                var edge = reverse ? (b, a) : (a, b);
                if (!_arrows.TryAdd(edge, arrow))
                {
                    return Fail(arrow.Later(_arrows[edge]), "The graph repeats an arrow.");
                }
            }
        }

        return true;
    }

    private Dagitty? Build()
    {
        var builder = new DagBuilder();
        var handles = _variables.ConvertAll(v => v.Latent ? builder.AddLatentVariable(v.Id) : builder.AddObservedVariable(v.Id));
        foreach (var (from, to) in _arrows.Keys)
        {
            builder.AddArrow(handles[from], handles[to]);
        }

        if (!builder.TryBuild(out var graph, out var faults))
        {
            // The reader has already ruled out every other build fault. Point to the last arrow of the
            // cycle in the text, even if the builder found it by starting at a different variable.
            var cycle = faults[0].Variables;
            var last = default(Location);
            for (var i = 1; i < cycle.Count; i++)
            {
                last = last.Later(_arrows[(cycle[i - 1].Index, cycle[i].Index)]);
            }

            Fail(last, "The graph contains a directed cycle.");
            return null;
        }

        return new Dagitty(graph, _variables, [.. _notes]);
    }

    private bool ReadProperties(DagittyVariable? variable, bool chainHasArrow)
    {
        while (!Take("]"))
        {
            var start = Here;
            if (!TryName(out var name))
            {
                return false;
            }

            if (name == "pos")
            {
                if (variable is null && !chainHasArrow)
                {
                    return Fail(start, "An arrow position requires an arrow.");
                }

                if (!TryCoordinates(2, out var value, out var x, out var y))
                {
                    return false;
                }

                if (variable is null)
                {
                    _notes.Add(new(start.Line, start.Column, "The arrow position was omitted."));
                }
                else
                {
                    variable.Position = (x, y);
                    variable.PositionText = value;
                }
            }
            else if (variable is null)
            {
                return Fail(start, "Only pos is supported on an arrow.");
            }
            else
            {
                switch (name)
                {
                    case "e" or "exposure":
                        variable.Exposure = true;
                        break;
                    case "o" or "outcome":
                        variable.Outcome = true;
                        break;
                    case "adjusted":
                        variable.Adjusted = true;
                        break;
                    case "latent":
                        variable.Latent = true;
                        break;
                    default:
                        return Fail(start, "Unsupported variable property.");
                }
            }

            Take(",");
        }

        return true;
    }

    private bool TryCoordinates(int count, [NotNullWhen(true)] out string? value, out double x, out double y)
    {
        value = null;
        x = y = 0;
        if (!Require("="))
        {
            return false;
        }

        var start = Here;
        if (!TryQuoted(out value))
        {
            return false;
        }

        var remaining = value.AsSpan();
        Span<double> numbers = stackalloc double[4];
        for (var i = 0; i < count; i++)
        {
            var comma = remaining.IndexOf(',');
            var number = (comma < 0 ? remaining : remaining[..comma]).Trim(' ');
            if ((comma < 0) != (i == count - 1) || number.StartsWith('+')
                || !double.TryParse(number, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out numbers[i]) || !double.IsFinite(numbers[i]))
            {
                return Fail(start, $"Expected {count} decimal coordinates separated by commas.");
            }

            remaining = remaining[(comma + 1)..];
        }

        (x, y) = (numbers[0], numbers[1]);
        return true;
    }

    private bool TryName([NotNullWhen(true)] out string? name)
    {
        if (Current == '"')
        {
            return TryQuoted(out name);
        }

        name = null;
        var start = Here;
        var first = _offset;
        if (Current == '-')
        {
            _offset++;
        }

        if (!Dagitty.IsBareCharacter(Current))
        {
            return Fail(start, "Expected a name.");
        }

        while (Dagitty.IsBareCharacter(Current))
        {
            _offset++;
        }

        name = text[first.._offset];
        SkipSpace();
        return true;
    }

    private bool TryQuoted([NotNullWhen(true)] out string? value)
    {
        value = null;
        if (Current != '"')
        {
            return Fail(Here, "Expected a quoted value.");
        }

        var first = ++_offset;
        while (_offset < text.Length && text[_offset] != '"')
        {
            if (text[_offset] is < ' ' or '\u007f')
            {
                return Fail(Here, "Invalid control character in a quoted value.");
            }

            // Only a backslash before a quote has special meaning. A doubled backslash stays doubled.
            _offset += StartsWith("\\\"") ? 2 : 1;
        }

        // Check for the closing quote before copying the value.
        var last = _offset;
        if (!Require("\""))
        {
            return false;
        }

        value = text[first..last].Replace("\\\"", "\"", StringComparison.Ordinal);
        return true;
    }

    private bool StartsWith(string token) => text.AsSpan(_offset).StartsWith(token, StringComparison.Ordinal);

    private bool Take(string token, bool insideBlock = true)
    {
        if (!StartsWith(token))
        {
            return false;
        }

        _offset += token.Length;
        SkipSpace(insideBlock);
        return true;
    }

    private bool Require(string token) => Take(token) || Fail(Here, $"Expected '{token}'.");

    private bool Fail(Location location, string reason)
    {
        _fault = new DagittyFault(location.Line, location.Column, reason);
        return false;
    }

    private void SkipSpace(bool insideBlock = true)
    {
        while (Current is ' ' or '\t' or '\n' or '\r' || (insideBlock && Current == ';'))
        {
            Advance();
        }
    }

    private void Advance()
    {
        var ch = text[_offset++];
        if (ch is '\r' or '\n')
        {
            if (ch != '\n' || _offset < 2 || text[_offset - 2] != '\r')
            {
                _line++;
            }

            _lineStart = _offset;
        }
    }

    private sealed class Group
    {
        public HashSet<int> Members { get; } = [];
        public IReadOnlyCollection<int>? Left { get; set; }
        public bool ChainHasArrow { get; set; }
        public bool Reverse { get; set; }
        public Location Arrow { get; set; }
    }

    private readonly record struct Location(int Line, int Column)
    {
        public Location Later(Location other) =>
            Line > other.Line || (Line == other.Line && Column > other.Column) ? this : other;
    }
}
