// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;
using Axiotypic.Causal.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

/// <summary>An immutable diagram specification. Labels and positions belong to the diagram, leaving the graph unchanged.</summary>
public sealed class DagDiagram
{
    private readonly DagLayout _layout;
    private readonly DiagramLabels _labels;
    private readonly DiagramView _view;

    internal DagDiagram(DagLayout layout) : this(layout, new(), new())
    {
    }

    private DagDiagram(DagLayout layout, DiagramLabels labels, DiagramView view)
    {
        _layout = layout;
        _labels = labels;
        _view = view;
    }

    /// <summary>Returns a diagram with new placement constraints for the same graph.</summary>
    /// <exception cref="ArgumentException">The layout belongs to a different graph snapshot.</exception>
    public DagDiagram WithLayout(DagLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Graph != _layout.Graph)
        {
            throw new ArgumentException("The layout belongs to another graph.", nameof(layout));
        }

        return new(layout, _labels, _view);
    }

    /// <summary>Returns a diagram with a new label. Each line break in the label starts a new line.</summary>
    /// <exception cref="ArgumentException">The variable is foreign or the label is blank.</exception>
    public DagDiagram WithLabel(DagVariable variable, string label)
    {
        _layout.Graph.Parents(variable);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return new(_layout, _labels with { Names = _labels.Names.SetItem(variable, label) }, _view);
    }

    /// <summary>Returns a diagram that breaks a label at spaces where a line would be wider than this.</summary>
    /// <remarks>
    /// The width is for the text, without the space around it, in page units. It applies to every label, including the IDs
    /// of variables that have no other label. A word that is wider keeps its full width.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a positive finite number.</exception>
    public DagDiagram WithMaximumLabelWidth(double width)
    {
        if (!double.IsFinite(width) || width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The width must be a positive finite number.");
        }

        return new(_layout, _labels with { MaximumWidth = width }, _view);
    }

    /// <summary>Emphasizes one open trail with thicker arrows. Each arrow still points from cause to effect.</summary>
    /// <remarks>
    /// The trail replaces the path, the decision and the adjusted variables of an earlier highlight. The diagram keeps its
    /// treatment and outcome, and any arrows that an adjustment view or intervention hides. If the trail or a route that opens
    /// it uses a hidden arrow, the summary says that the trail belongs to the original graph. To start again without a view,
    /// highlight the trail on a new diagram.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A variable or edge of the trail, or of a route that opens one of its colliders, is absent from this graph.
    /// </exception>
    public DagDiagram Highlight(OpenTrail trail)
    {
        ArgumentNullException.ThrowIfNull(trail);
        var path = trail.Variables;
        // Each successful edge check establishes membership for the next step.
        if (!_layout.Graph.Variables.Contains(path[0]))
        {
            throw new ArgumentException("The trail starts outside this graph.", nameof(trail));
        }

        for (int i = 1; i < path.Count; i++)
        {
            var previous = path[i - 1];
            var next = path[i];
            if (!_layout.Graph.Children(previous).Contains(next) && !_layout.Graph.Parents(previous).Contains(next))
            {
                throw new ArgumentException("The trail uses an edge outside this graph.", nameof(trail));
            }
        }

        // A trail from a later graph can have the same arrows here, but open through one that this graph lacks.
        foreach (var collider in trail.Colliders)
        {
            var route = trail.OpeningRoute(collider);
            for (int i = 1; i < route.Count; i++)
            {
                if (!_layout.Graph.Children(route[i - 1]).Contains(route[i]))
                {
                    throw new ArgumentException("The trail opens through an edge outside this graph.", nameof(trail));
                }
            }
        }

        return new(_layout, _labels, new DiagramView { Path = path, Trail = trail }.Over(_view));
    }

    /// <summary>Labels the endpoints, outlines the candidate set twice and highlights the first reported open trail,
    /// or the first directed path if there is no open trail.</summary>
    /// <remarks>
    /// The report replaces an earlier highlight, and keeps the arrows that an adjustment view or intervention hides. An
    /// intervention accepts a report about the same treatment. An adjustment view needs the same outcome too.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The report belongs to a different graph snapshot, or its question does not fit the view that hides arrows.
    /// </exception>
    public DagDiagram Highlight(AdjustmentCheck report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Show(report.Question.Graph, DiagramView.From(report));
    }

    /// <summary>Shows the adjustment decision and just the path of the selected diagnostic, if it has one.</summary>
    /// <remarks>
    /// Hidden arrows stay, as they do without a diagnostic. An intervention accepts a report about the same treatment. An
    /// adjustment view needs the same outcome too.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The report belongs to a different graph snapshot, its question does not fit the view that hides arrows, or the
    /// diagnostic belongs to a different report.
    /// </exception>
    public DagDiagram Highlight(AdjustmentCheck report, AdjustmentDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(diagnostic);
        if (!report.Report.Diagnostics.Contains(diagnostic))
        {
            throw new ArgumentException("Choose a diagnostic from this check.", nameof(diagnostic));
        }

        return Show(report.Question.Graph, DiagramView.From(report, diagnostic));
    }

    /// <summary>Shows a model decision. For an outcome model, marks the actual adjustment predictors and highlights
    /// the first reported open trail, falling back to the first directed path.</summary>
    /// <remarks>
    /// The report replaces an earlier highlight, and keeps the arrows that an adjustment view or intervention hides. An
    /// intervention accepts a report about the same treatment. An adjustment view needs the same outcome too. The report of a
    /// mechanism has neither, so it fits every view.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The report belongs to a different graph snapshot, or its question does not fit the view that hides arrows.
    /// </exception>
    public DagDiagram Highlight(ModelCheck report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Show(report.Graph, DiagramView.From(report));
    }

    /// <summary>Shows the model decision and just the path of the selected diagnostic, if it has one.</summary>
    /// <remarks>
    /// Hidden arrows stay, as they do without a diagnostic. An intervention accepts a report about the same treatment. An
    /// adjustment view needs the same outcome too. The report of a mechanism fits every view.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The report belongs to a different graph snapshot, its question does not fit the view that hides arrows, or the
    /// diagnostic belongs to a different report.
    /// </exception>
    public DagDiagram Highlight(ModelCheck report, ModelDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(diagnostic);
        if (!report.Diagnostics.Contains(diagnostic))
        {
            throw new ArgumentException("Choose a diagnostic from this check.", nameof(diagnostic));
        }

        return Show(report.Graph, DiagramView.From(report, diagnostic));
    }

    private DagDiagram Show(Dag graph, DiagramView report)
    {
        if (graph != _layout.Graph)
        {
            throw new ArgumentException("The report belongs to another graph.", nameof(report));
        }

        if (_view.Caption is not null && report.Treatment is not null
            && (_view.Treatment != report.Treatment || (_view.IsAdjustmentView && _view.Outcome != report.Outcome)))
        {
            throw new ArgumentException("The report is about another question than the view that hides arrows. Highlight it on a diagram without that view.", nameof(report));
        }

        return new(_layout, _labels, report.Over(_view));
    }

    /// <summary>Hides the first arrow on each directed path from the question's treatment to its outcome.</summary>
    /// <remarks>
    /// This replaces an intervention or another adjustment view. It keeps a highlight, unless that is the report of another
    /// question.
    /// </remarks>
    /// <exception cref="ArgumentException">The question belongs to a different graph snapshot.</exception>
    public DagDiagram CreateAdjustmentView(TotalEffectQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (question.Graph != _layout.Graph)
        {
            throw new ArgumentException("The question belongs to another graph.", nameof(question));
        }

        return new DagDiagram(_layout, _labels, _view.For(question.Treatment, question.Outcome)).CreateAdjustmentView();
    }

    /// <summary>Shows the adjustment view for the highlighted total effect, keeping its decision and path.</summary>
    /// <exception cref="InvalidOperationException">The diagram has no treatment and outcome.</exception>
    public DagDiagram CreateAdjustmentView()
    {
        if (_view.Treatment is not { } treatment || _view.Outcome is not { } outcome)
        {
            throw new InvalidOperationException("Supply a total effect question or highlight its check first.");
        }

        var graph = _layout.Graph;
        var reachesOutcome = graph.Ancestors(outcome).ToHashSet();
        reachesOutcome.Add(outcome);
        return new(_layout, _labels, _view with
        {
            Caption = "Adjustment check hides the first arrow on each causal path.",
            IsAdjustmentView = true,
            Hidden = [.. graph.Children(treatment).Where(reachesOutcome.Contains).Select(child => (treatment, child))],
        });
    }

    /// <summary>Shows a fixed treatment value and hides every arrow into the treatment, including latent causes.</summary>
    /// <remarks>
    /// This replaces an adjustment view or another intervention. It keeps a highlight, unless that is the report of a question
    /// about another treatment. For a category, a date or an integer that a double cannot hold exactly, use
    /// <see cref="InterveneAt"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The treatment belongs to a different graph snapshot.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    /// <exception cref="ArgumentNullException">The treatment is null.</exception>
    public DagDiagram Intervene(DagVariable treatment, double value) => InterveneAt(treatment, value);

    /// <summary>
    /// Shows a fixed treatment value of any type and hides every arrow into the treatment, including latent causes.
    /// </summary>
    /// <remarks>
    /// The caption writes the value as <see cref="OutcomeComparison.TreatedLabel"/> and
    /// <see cref="OutcomeComparison.ControlLabel"/> do, and escapes it as <see cref="DiagramLayout.Summary"/> does. The diagram
    /// has no data, so it cannot check that the value was observed or find its category. If a category has several spellings,
    /// pass <see cref="OutcomeComparison.Treated"/> or <see cref="OutcomeComparison.Control"/> to show the spelling that the
    /// comparison uses.
    /// <para>
    /// To show an instant, pass a UTC <see cref="DateTime"/> or a <see cref="DateTimeOffset"/>. The conversion to
    /// <see cref="SeriesValue"/> drops <see cref="DateTime.Kind"/>, so a local time keeps its clock time but is labeled as UTC.
    /// Convert it with <see cref="DateTime.ToUniversalTime"/> first.
    /// </para>
    /// <para>
    /// This replaces an adjustment view or another intervention. It keeps a highlight, unless that is the report of a question
    /// about another treatment.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The treatment belongs to a different graph snapshot, or the value is missing or a null string.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The value is a number that is not finite.</exception>
    /// <exception cref="ArgumentNullException">The treatment is null.</exception>
    public DagDiagram InterveneAt(DagVariable treatment, SeriesValue value)
    {
        ArgumentNullException.ThrowIfNull(treatment);
        IReadOnlyList<DagVariable> parents;
        try
        {
            parents = _layout.Graph.Parents(treatment);
        }
        catch (ArgumentException exception)
        {
            // The graph names its own parameter.
            throw new ArgumentException("The treatment does not belong to this graph.", nameof(treatment), exception);
        }

        if (IsMissing(value))
        {
            throw new ArgumentException("The intervention value must not be missing.", nameof(value));
        }

        if (!IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "The intervention value must be finite.");
        }

        return new(_layout, _labels, _view.For(treatment, null) with
        {
            IsAdjustmentView = false,
            Caption = $"Intervention at {DiagramText.Escape(TreatmentLabel.Format(value))} hides arrows into the treatment.",
            Hidden = [.. parents.Select(parent => (parent, treatment))],
        });
    }

    // Every missing value has the same text. Only a string can have that text and not be missing.
    private static bool IsMissing(SeriesValue value) => value.DataType switch
    {
        SeriesDataType.String => value == SeriesValue.FromString(null!),
        SeriesDataType.NaString => value.ToNaString().IsNa,
        _ => value.ToString() == NaValue.NaValueLabel
    };

    private static bool IsFinite(SeriesValue value)
    {
        return value.DataType switch
        {
            SeriesDataType.Float16 => Check(value.ToFloat16()),
            SeriesDataType.Float32 => Check(value.ToFloat32()),
            SeriesDataType.Float64 => Check(value.ToFloat64()),
            SeriesDataType.NaFloat16 => Check(value.ToNaFloat16()),
            SeriesDataType.NaFloat32 => Check(value.ToNaFloat32()),
            SeriesDataType.NaFloat64 => Check(value.ToNaFloat64()),
            _ => true
        };

        // The types that allow NA implement this check only through the interface.
        static bool Check<T>(T number) where T : INumberBase<T> => T.IsFinite(number);
    }

    /// <summary>Chooses the page size, and returns the picture, geometry and text summary.</summary>
    /// <remarks>
    /// The layout looks for a small page with whole dimensions that holds the variables, pins and arrows. The search
    /// has a limit, so a smaller page may also work. A caption gets room above or below the visible graph at its normal
    /// size. To keep the variables in place across views, pass the same page size to each view.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The text style is null.</exception>
    /// <exception cref="TypographyException">A label cannot be set in this style.</exception>
    /// <exception cref="InvalidOperationException">
    /// The pins overlap or conflict with the layers, the page cannot grow enough to fit the caption at this scale,
    /// or this font leaves too little room in an outline for the treatment or outcome label.
    /// </exception>
    public DiagramLayout Layout(TextStyle textStyle)
    {
        ArgumentNullException.ThrowIfNull(textStyle);
        return LayeredLayout.Draw(_layout, _labels, _view, null, textStyle);
    }

    /// <summary>Lays the diagram out on a page of this size, and returns the picture, geometry and text summary.</summary>
    /// <exception cref="ArgumentNullException">The text style is null.</exception>
    /// <exception cref="TypographyException">A label cannot be set in this style.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page is too small, the pins overlap or conflict with the layers, or this font leaves too little room in an outline
    /// for the treatment or outcome label. If the layout finds a larger page that works, the message gives its size.
    /// </exception>
    public DiagramLayout Layout(SizeD size, TextStyle textStyle)
    {
        ArgumentNullException.ThrowIfNull(textStyle);
        return LayeredLayout.Draw(_layout, _labels, _view, size, textStyle);
    }
}
