// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    // Reserve omitted parameter names too. An unrelated new variable must never satisfy
    // an original fitted model's prediction binding by name.
    internal void ReserveInputs(ParameterDraws source)
    {
        _names.UnionWith(source.Parameters.Select(block => block.Name));
        _names.UnionWith(source.Variables.Select(variable => variable.Name));
    }

    internal Expr UpdateInput(int length, Dimension? dimension)
    {
        var input = new Expr(Operation.Fitted, length, owner: _owner, offset: _count, dimension: dimension);
        _count = checked(_count + length);
        return input;
    }

    internal UpdatePlan PrepareUpdate((VariableDraws, int)[] inputs, VariableDraws[] retained, List<Expr> custom)
        => new(_count, inputs, retained, [.. _parameters], [.. _priors], [.. _outputs],
            [.. _observations.Select(o => Functions.Sum(o.Terms)), .. custom],
            [.. _observations.Where(o => o.Continuous is not null)], [.. _outcomes], _target, _densityId);
}
