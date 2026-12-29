// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Causal;

internal sealed class DagittyReader(string text)
{
    private const int MaxDepth = 64;
    private readonly Dictionary<string, int> _indices = new(StringComparer.Ordinal);
    private readonly List<DagittyVariable> _variables = [];
    private readonly Dictionary<(int From, int To), Location> _arrows = [];
    private readonly List<DagittyNote> _notes = [];
    private int _offset;
    private int _line = 1;
    private int _lineStart;

    private Location Here => new(_line, _offset - _lineStart + 1);
    private char Current => _offset < text.Length ? text[_offset] : '\0';

    public Dagitty Read()
    {
        if (text.Length > Dagitty.MaxLength)
        {
            while (_offset < Dagitty.MaxLength)
            {
                Advance();
            }

            throw Here.Fault("The text exceeds 1,000,000 UTF-16 code units.");
        }

        SkipSpace(insideBlock: false);
        if (!Take("dag", insideBlock: false))
        {
            throw Here.Fault("Expected a dag block.");
        }

        Require("{");
        ReadGroups();
        if (_offset != text.Length)
        {
            throw Here.Fault("Unexpected text after the dag block.");
        }

        return Build();
    }

    private void ReadGroups()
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
                    throw Here.Fault("Expected a variable or group after the arrow.");
                }

                Take("}", insideBlock: parents.Count > 0);
                if (parents.Count == 0)
                {
                    return;
                }

                endpoint = group.Members;
                group = parents.Pop();
            }
            else if (Current == '{')
            {
                if (parents.Count == MaxDepth)
                {
                    throw Here.Fault("Groups cannot nest more than 64 levels deep.");
                }

                Require("{");
                parents.Push(group);
                group = new Group();
                continue;
            }
            else
            {
                var start = Here;
                var id = Name();
                if (Current == '=')
                {
                    if (group.Left is not null || id != "bb")
                    {
                        throw start.Fault("Only a bounding box assignment is supported.");
                    }

                    Coordinates(4);
                    _notes.Add(new(start.Line, start.Column, "The graph bounding box was omitted."));
                    continue;
                }

                var index = Declare(id, start);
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
                group.ChainHasArrow |= Connect(left, endpoint, group.Reverse, group.Arrow);
                group.Left = null;
            }

            if (Current == '[')
            {
                if (variable is null && left is null)
                {
                    throw Here.Fault("A group cannot have properties.");
                }

                // A bracket ends the statement. In X -> Y [pos=...] the position belongs to the arrow.
                Require("[");
                Properties(left is null ? variable : null, group.ChainHasArrow);
            }
            else if (StartsWith("<->") || StartsWith("--") || StartsWith("<-@") || Current == '@')
            {
                throw Here.Fault("Only directed arrows are supported.");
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

    private int Declare(string id, Location start)
    {
        if (!Dagitty.IsValidId(id))
        {
            throw start.Fault("Invalid or reserved variable ID.");
        }

        if (!_indices.TryGetValue(id, out var index))
        {
            index = _variables.Count;
            if (index == Dagitty.MaxVariables)
            {
                throw start.Fault("The graph exceeds 10,000 variables.");
            }

            _indices.Add(id, index);
            _variables.Add(new DagittyVariable(id));
        }

        return index;
    }

    private bool Connect(IReadOnlyCollection<int> left, IReadOnlyCollection<int> right, bool reverse, Location arrow)
    {
        if (left.Count == 0 || right.Count == 0)
        {
            return false;
        }

        if ((long)left.Count * right.Count > Dagitty.MaxArrows - _arrows.Count)
        {
            throw arrow.Fault("The graph exceeds 100,000 arrows.");
        }

        foreach (var a in left)
        {
            foreach (var b in right)
            {
                if (a == b)
                {
                    throw arrow.Fault("A variable cannot point to itself.");
                }

                var edge = reverse ? (b, a) : (a, b);
                if (!_arrows.TryAdd(edge, arrow))
                {
                    throw arrow.Later(_arrows[edge]).Fault("The graph repeats an arrow.");
                }
            }
        }

        return true;
    }

    private Dagitty Build()
    {
        var builder = new DagBuilder();
        var handles = _variables.ConvertAll(v => v.Latent ? builder.Latent(v.Id) : builder.Observed(v.Id));
        foreach (var (from, to) in _arrows.Keys)
        {
            builder.Arrow(handles[from], handles[to]);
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

            throw last.Fault("The graph contains a directed cycle.");
        }

        return new Dagitty(graph, _variables, [.. _notes]);
    }

    private void Properties(DagittyVariable? variable, bool chainHasArrow)
    {
        while (!Take("]"))
        {
            var start = Here;
            var name = Name();
            if (name == "pos")
            {
                if (variable is null && !chainHasArrow)
                {
                    throw start.Fault("An arrow position requires an arrow.");
                }

                var (value, x, y) = Coordinates(2);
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
                throw start.Fault("Only pos is supported on an arrow.");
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
                        throw start.Fault("Unsupported variable property.");
                }
            }

            Take(",");
        }
    }

    private (string Value, double X, double Y) Coordinates(int count)
    {
        Require("=");
        var start = Here;
        var value = Quoted();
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
                throw start.Fault($"Expected {count} decimal coordinates separated by commas.");
            }

            remaining = remaining[(comma + 1)..];
        }

        return (value, numbers[0], numbers[1]);
    }

    private string Name()
    {
        if (Current == '"')
        {
            return Quoted();
        }

        var start = Here;
        var first = _offset;
        if (Current == '-')
        {
            _offset++;
        }

        if (!Dagitty.IsBareCharacter(Current))
        {
            throw start.Fault("Expected a name.");
        }

        while (Dagitty.IsBareCharacter(Current))
        {
            _offset++;
        }

        var name = text[first.._offset];
        SkipSpace();
        return name;
    }

    private string Quoted()
    {
        if (Current != '"')
        {
            throw Here.Fault("Expected a quoted value.");
        }

        var first = ++_offset;
        while (_offset < text.Length && text[_offset] != '"')
        {
            if (text[_offset] is < ' ' or '\u007f')
            {
                throw Here.Fault("Invalid control character in a quoted value.");
            }

            // Only a backslash before a quote has special meaning. A doubled backslash stays doubled.
            _offset += StartsWith("\\\"") ? 2 : 1;
        }

        var value = text[first.._offset].Replace("\\\"", "\"", StringComparison.Ordinal);
        Require("\"");
        return value;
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

    private void Require(string token)
    {
        if (!Take(token))
        {
            throw Here.Fault($"Expected '{token}'.");
        }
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
        public DagittyFormatException Fault(string reason) => new(Line, Column, reason);

        public Location Later(Location other) =>
            Line > other.Line || (Line == other.Line && Column > other.Column) ? this : other;
    }
}
