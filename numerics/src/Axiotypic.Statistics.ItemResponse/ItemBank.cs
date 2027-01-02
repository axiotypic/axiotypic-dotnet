// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiotypic.Content;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Items whose values are known, and the spread of ability in the population they were made for.</summary>
/// <remarks>
/// <para>
/// The log odds of a yes are <c>discrimination * (ability - difficulty)</c>. The population has a mean ability of 0 and a
/// standard deviation of 1. Published lists use several forms, and scores from the wrong form look plausible. Choose the
/// method that matches the list.
/// </para>
/// <list type="table">
/// <listheader><term>Form in the list</term><description>Method</description></listheader>
/// <item><term><c>a(θ − b)</c> in log odds</term>
/// <description><see cref="FromDifficulty"/></description></item>
/// <item><term><c>aθ + d</c> in log odds</term>
/// <description><see cref="FromIntercept"/></description></item>
/// <item><term><c>1.702a(θ − b)</c>, or a normal curve of <c>a(θ − b)</c></term>
/// <description><see cref="FromNormalMetric"/></description></item>
/// <item><term>Rasch, <c>θ − b</c></term>
/// <description><see cref="FromRasch"/></description></item>
/// </list>
/// <para>A bank does not change. It is safe to use from several threads at once.</para>
/// </remarks>
public sealed class ItemBank : IContentSource
{
    private const double MinimumDiscrimination = 0.001;
    private const double MaximumDiscrimination = 100;
    private const double MaximumDifficulty = 1_000;
    internal const string DiscriminationLimits = "from 0.001 to 100 in log odds";
    internal const string DifficultyLimits = "from -1,000 to 1,000";

    private readonly ImmutableArray<BankItem> _items;
    private readonly Dictionary<string, BankItem> _byName;

    private ItemBank(ImmutableArray<BankItem> items, Dictionary<string, BankItem> byName, AbilityPrior prior)
    {
        _items = items;
        _byName = byName;
        Prior = prior;
    }

    /// <summary>Gets the items, in the order in which they were given.</summary>
    public IReadOnlyList<BankItem> Items => _items;

    /// <summary>
    /// Gets the spread of ability that <see cref="ScoreMethod.PosteriorMean"/>, <see cref="ScoreMethod.PosteriorMode"/> and
    /// <see cref="Simulate"/> use. It is <see cref="AbilityPrior.StandardNormal"/> unless <see cref="WithPrior"/> changed it, or
    /// the bank comes from a fit with groups or an estimated shape.
    /// </summary>
    public AbilityPrior Prior { get; }

    /// <summary>
    /// Gets what a file from <see cref="Save"/> keeps from the answers of a fit, which is always
    /// <see cref="SavedTrainingData.None"/>.
    /// </summary>
    /// <remarks>
    /// The file has no answers and no names of people. It does have the names of the items, which can say something about the
    /// people who were asked.
    /// </remarks>
    public SavedTrainingData TrainingData { get; } = SavedTrainingData.None;

    /// <summary>Reads one saved bank to the end of a stream, and leaves the stream open.</summary>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <returns>
    /// The bank. On the same machine and version of .NET, it gives the scores of the saved bank bit for bit. Elsewhere the last
    /// digits can differ, because .NET takes functions such as the logarithm from the system.
    /// </returns>
    /// <exception cref="FormatException">
    /// The file is damaged, has an unknown format or version, or exceeds a limit. A file from <see cref="ItemFit.Save"/> has
    /// another format. Load it with <see cref="ItemFit.Load"/> and take its <see cref="ItemFit.Bank"/>.
    /// </exception>
    public static ItemBank Load(Stream source, SavedFileLimits? limits = null) =>
        ItemBankFormat.Load(source, limits ?? SavedFileLimits.Default);

    /// <summary>Reads a list whose log odds are <c>discrimination * (ability - difficulty)</c>.</summary>
    /// <param name="items">The name of each item. Names must differ.</param>
    /// <param name="discrimination">The discrimination of each item, from 0.001 to 100.</param>
    /// <param name="difficulty">The difficulty of each item, from −1,000 to 1,000.</param>
    /// <returns>The bank, which keeps copies of the values.</returns>
    /// <exception cref="ArgumentException">
    /// There are no items, the lists differ in length, or a name is missing, empty or used twice.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A value is outside its limits. A negative discrimination usually means that an answer was coded the wrong way round.
    /// </exception>
    public static ItemBank FromDifficulty(
        IEnumerable<string> items, IEnumerable<double> discrimination, IEnumerable<double> difficulty)
    {
        var (names, slopes, places) = Read(items, discrimination, difficulty);
        for (var i = 0; i < names.Length; i++)
        {
            CheckDiscrimination(names[i], slopes[i], slopes[i], nameof(discrimination));
            CheckDifficulty(names[i], places[i], places[i], nameof(difficulty));
        }

        return Create(names, slopes, places, nameof(items));
    }

    /// <summary>Reads a list whose log odds are <c>slope * ability + intercept</c>.</summary>
    /// <remarks>A larger intercept means an easier item. The difficulty in the bank is <c>-intercept / slope</c>.</remarks>
    /// <param name="items">The name of each item. Names must differ.</param>
    /// <param name="slope">The slope of each item, from 0.001 to 100. It is also the discrimination.</param>
    /// <param name="intercept">
    /// The intercept of each item, which is the log odds of a yes at an ability of 0. The difficulty it gives must be from
    /// −1,000 to 1,000.
    /// </param>
    /// <returns>The bank, which keeps copies of the values.</returns>
    /// <inheritdoc cref="FromDifficulty" path="/exception"/>
    public static ItemBank FromIntercept(IEnumerable<string> items, IEnumerable<double> slope, IEnumerable<double> intercept)
    {
        var (names, slopes, places) = Read(items, slope, intercept);
        for (var i = 0; i < names.Length; i++)
        {
            CheckDiscrimination(names[i], slopes[i], slopes[i], nameof(slope));
            var given = places[i];
            places[i] = Settle(-given / slopes[i], -MaximumDifficulty, MaximumDifficulty);
            CheckDifficulty(names[i], given, places[i], nameof(intercept));
        }

        return Create(names, slopes, places, nameof(items));
    }

    /// <summary>
    /// Reads a list whose log odds are <c>1.702 * discrimination * (ability - difficulty)</c>, or whose chance of a yes
    /// follows a normal curve of <c>discrimination * (ability - difficulty)</c>.
    /// </summary>
    /// <remarks>
    /// The bank multiplies each discrimination by 1.702. The chance then differs from the normal curve by less than 0.01. If a
    /// list says that its factor is 1.7, multiply by 1.7 yourself and call <see cref="FromDifficulty"/>.
    /// </remarks>
    /// <param name="items">The name of each item. Names must differ.</param>
    /// <param name="discrimination">
    /// The discrimination of each item, without the factor. With it, the value must be from 0.001 to 100.
    /// </param>
    /// <param name="difficulty">The difficulty of each item, from −1,000 to 1,000.</param>
    /// <returns>The bank, which keeps copies of the values.</returns>
    /// <inheritdoc cref="FromDifficulty" path="/exception"/>
    public static ItemBank FromNormalMetric(
        IEnumerable<string> items, IEnumerable<double> discrimination, IEnumerable<double> difficulty)
    {
        var (names, slopes, places) = Read(items, discrimination, difficulty);
        for (var i = 0; i < names.Length; i++)
        {
            var given = slopes[i];
            slopes[i] = Settle(given * BankItem.NormalMetric, MinimumDiscrimination, MaximumDiscrimination);
            CheckDiscrimination(names[i], given, slopes[i], nameof(discrimination));
            CheckDifficulty(names[i], places[i], places[i], nameof(difficulty));
        }

        return Create(names, slopes, places, nameof(items));
    }

    /// <summary>Reads a Rasch list, whose log odds are <c>ability - difficulty</c>.</summary>
    /// <remarks>
    /// On a Rasch scale ability has its own mean and standard deviation, which the list of items does not hold. Look for them
    /// in the same source. In the bank every item has a discrimination equal to that standard deviation, and a difficulty of
    /// <c>(difficulty - abilityMean) / abilityStandardDeviation</c>. Scores are on the scale of the bank. To put a score back
    /// on the scale of the list, multiply it by the standard deviation and add the mean.
    /// </remarks>
    /// <param name="items">The name of each item. Names must differ.</param>
    /// <param name="difficulty">
    /// The difficulty of each item on the scale of the list. The difficulty in the bank must be from −1,000 to 1,000.
    /// </param>
    /// <param name="abilityMean">The mean ability of the population on the scale of the list.</param>
    /// <param name="abilityStandardDeviation">
    /// The standard deviation of ability in the population on the scale of the list, from 0.001 to 100.
    /// </param>
    /// <returns>The bank, which keeps copies of the values.</returns>
    /// <exception cref="ArgumentException">
    /// There are no items, the lists differ in length, or a name is missing, empty or used twice.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside its limits, or the mean is not finite.</exception>
    public static ItemBank FromRasch(
        IEnumerable<string> items, IEnumerable<double> difficulty, double abilityMean, double abilityStandardDeviation)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(difficulty);
        if (!double.IsFinite(abilityMean))
        {
            throw new ArgumentOutOfRangeException(nameof(abilityMean), abilityMean, "The mean must be finite.");
        }

        if (!(abilityStandardDeviation is >= MinimumDiscrimination and <= MaximumDiscrimination))
        {
            throw new ArgumentOutOfRangeException(nameof(abilityStandardDeviation), abilityStandardDeviation,
                "The standard deviation must be from 0.001 to 100.");
        }

        string[] names = [.. items];
        double[] places = [.. difficulty];
        CheckLength(names, places, nameof(difficulty));
        for (var i = 0; i < names.Length; i++)
        {
            var given = places[i];
            places[i] = Settle((given - abilityMean) / abilityStandardDeviation, -MaximumDifficulty, MaximumDifficulty);
            CheckDifficulty(names[i], given, places[i], nameof(difficulty));
        }

        var slopes = new double[names.Length];
        Array.Fill(slopes, abilityStandardDeviation);
        return Create(names, slopes, places, nameof(items));
    }

    /// <summary>Makes a bank with the same items and another spread of ability, such as the curve of one group.</summary>
    /// <remarks>
    /// The prior is on the scale of the bank. Two people with the same answers get the same score only if both scores use the
    /// same prior.
    /// </remarks>
    /// <param name="prior">The spread of ability.</param>
    /// <returns>The new bank. This one does not change.</returns>
    public ItemBank WithPrior(AbilityPrior prior)
    {
        ArgumentNullException.ThrowIfNull(prior);

        return new ItemBank(_items, _byName, prior);
    }

    /// <summary>
    /// Gets the information that all the items give together at an ability. If a person answers every item, one over its
    /// square root is about the standard error of a score that does not use a prior.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The ability is not finite.</exception>
    public double Information(double ability)
    {
        BankItem.ThrowIfNotFinite(ability);
        var sum = 0.0;
        foreach (var item in _items)
        {
            sum += item.InformationUnchecked(ability);
        }

        return sum;
    }

    /// <summary>Scores each person from the items that they answered.</summary>
    /// <remarks>
    /// The errors treat the item values as exact. If the values came from a fit to a small group of people, the true errors
    /// are larger.
    /// </remarks>
    /// <param name="responses">The answers. Every item in them must be in the bank.</param>
    /// <param name="method">How to score. The default always gives a score and has a small typical error.</param>
    /// <param name="cancellationToken">Stops the scoring.</param>
    /// <returns>A score for each person, in the order of <see cref="ItemResponses.People"/>.</returns>
    /// <exception cref="ArgumentException">An item is not in the bank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not known.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public AbilityScores Score(ItemResponses responses, ScoreMethod method = ScoreMethod.PosteriorMean,
        CancellationToken cancellationToken = default) =>
        ScoreWith(scoring: null, responses, method, cancellationToken);

    /// <summary>Scores each person, and tells a test how far the work has come.</summary>
    /// <param name="scoring">
    /// Runs on the calling thread with the place of each person, after the check of the token and before the calculation. Only
    /// tests give one.
    /// </param>
    /// <param name="responses">The answers.</param>
    /// <param name="method">How to score.</param>
    /// <param name="cancellationToken">Stops the scoring.</param>
    internal AbilityScores ScoreWith(Action<int>? scoring, ItemResponses responses, ScoreMethod method,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responses);
        CheckMethod(method);
        var items = FindItems(responses);
        var scores = new AbilityScore[responses.People.Count];
        var likelihood = new AbilityLikelihood(items.Length);
        for (var person = 0; person < scores.Length; person++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            likelihood.Clear();
            AddAnswers(likelihood, items, responses, person);
            scoring?.Invoke(person);
            scores[person] = Score(likelihood, method, cancellationToken);
        }

        return new AbilityScores(responses.People, scores, method);
    }

    /// <summary>Checks whether the answers of each person follow the difficulty of the items.</summary>
    /// <remarks>
    /// <para>
    /// The model says that a person fails hard items sooner than easy ones. Someone who guesses, loses interest halfway or has an
    /// answer sheet that was read wrongly can fail easy items and pass hard ones. The score of that person means little.
    /// </para>
    /// <para>
    /// The check compares the answers of a person with the items alone, so it works if people answered different items, and for
    /// a single person. It uses <see cref="Prior"/> to say which abilities are likely. It treats the values of the items as exact.
    /// </para>
    /// <para>The result does not depend on the number of threads.</para>
    /// </remarks>
    /// <param name="responses">The answers. Every item in them must be in the bank.</param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>A check for each person, in the order of <see cref="ItemResponses.People"/>.</returns>
    /// <exception cref="ArgumentException">An item is not in the bank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of threads is neither positive nor −1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public PersonChecks CheckPeople(ItemResponses responses, int maxDegreeOfParallelism = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(responses);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        var items = FindItems(responses);
        var checks = new PersonCheck[responses.People.Count];
        ReplicateLoop.Run(checks.Length, maxDegreeOfParallelism, () => new PersonPatternTest(items.Length, Prior), (person, test) =>
        {
            test.Likelihood.Clear();
            AddAnswers(test.Likelihood, items, responses, person);
            var (agreement, pValue) = test.Run(cancellationToken);
            checks[person] = new PersonCheck(responses.People[person], test.Likelihood.Count, agreement, pValue);
        }, finish: null, progress: null, cancellationToken);

        return new PersonChecks(ImmutableCollectionsMarshal.AsImmutableArray(checks));
    }

    /// <summary>Scores one person.</summary>
    /// <remarks>
    /// A person with no answers gets the mean and the standard deviation of <see cref="Prior"/> from
    /// <see cref="ScoreMethod.PosteriorMean"/>, and its highest point from <see cref="ScoreMethod.PosteriorMode"/>. The other
    /// methods give no finite score.
    /// </remarks>
    /// <param name="items">The items that the person answered.</param>
    /// <param name="answers">The answer to each of those items, 1 for a yes and 0 for a no.</param>
    /// <param name="method">How to score. The default always gives a score and has a small typical error.</param>
    /// <returns>The score. Its error treats the item values as exact.</returns>
    /// <exception cref="ArgumentException">
    /// The lists differ in length, an item is not in the bank or appears twice, or an answer is not 0 or 1.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not known.</exception>
    public AbilityScore ScorePerson(IReadOnlyList<string> items, IReadOnlyList<int> answers,
        ScoreMethod method = ScoreMethod.PosteriorMean)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(answers);
        CheckMethod(method);
        var likelihood = new AbilityLikelihood(Math.Min(items.Count, _items.Length));
        foreach (var (item, answer) in ReadAnswers(items, answers))
        {
            likelihood.Add(item, answer);
        }

        return Score(likelihood, method, CancellationToken.None);
    }

    /// <summary>Simulates people from <see cref="Prior"/> who answer every item.</summary>
    /// <remarks>
    /// The people are called "person 1", "person 2" and so on. The same bank, seed and place in the list give the same person,
    /// however many people and threads there are. <see cref="ItemResponses.TrueAbilities"/> holds the ability of each.
    /// </remarks>
    /// <param name="people">The number of people, at least 1.</param>
    /// <param name="seed">The seed of the random numbers.</param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the simulation.</param>
    /// <returns>The answers and the abilities behind them.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The number of people is less than 1 or gives more answers than an array can hold, or the number of threads is neither
    /// positive nor −1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public ItemResponses Simulate(int people, ulong seed, int maxDegreeOfParallelism = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(people, 1);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        if ((long)people * _items.Length > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(people), people, "There are too many answers for an array.");
        }

        var names = new string[people];
        var abilities = new double[people];
        var answers = new bool[people * _items.Length];
        ReplicateLoop.Run(people, maxDegreeOfParallelism, () => this, (person, bank) =>
        {
            // The order of the draws is part of the replay contract: a uniform value for the curve if the prior mixes
            // several, a normal value for the ability, and then a uniform value for each item. A curve with an estimated
            // shape takes one uniform value for the ability instead.
            var random = PhiloxStreams.Create(seed, RandomStreamOperation.NumericsItemResponses, job: person);
            var ability = bank.DrawAbility(random);
            abilities[person] = ability;
            names[person] = FormattableString.Invariant($"person {person + 1L}");
            var row = answers.AsSpan(person * bank._items.Length, bank._items.Length);
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = random.NextDouble() < bank._items[i].ProbabilityUnchecked(ability);
            }
        }, finish: null, progress: null, cancellationToken);

        return ItemResponses.CreateFull(names, [.. _items.Select(item => item.Name)], answers, abilities);
    }

    /// <summary>Writes the items, their values and <see cref="Prior"/> to a stream as one complete file, and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing if the bank cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The name of an item is not valid Unicode, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        ItemBankFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Shows a table of the items and their values.</summary>
    /// <remarks>
    /// <see cref="ContentOptions.MaxRows"/> limits the items shown, and leaves out items from the middle.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var (rows, omitted) = ShownRows.Choose(_items.Length, options);
        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows.Select(row => _items[row]),
            new ContentColumn<BankItem>("Item", item => item.Name),
            new ContentColumn<BankItem>("Discrimination", item => item.Discrimination),
            new ContentColumn<BankItem>("Difficulty", item => item.Difficulty)))
        {
            Notes = ["The log odds of a yes are discrimination × (ability − difficulty).", options.Text($"The prior is {Prior}.")],
            OmittedRows = omitted,
        });
    }

    /// <summary>Writes the items as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Checks the answers of one person, and finds each item in the bank.</summary>
    /// <exception cref="ArgumentException">
    /// The lists differ in length, an item is not in the bank or appears twice, or an answer is not 0 or 1.
    /// </exception>
    internal List<(BankItem Item, bool Answer)> ReadAnswers(IReadOnlyList<string> items, IReadOnlyList<int> answers)
    {
        if (answers.Count != items.Count)
        {
            throw new ArgumentException($"There are {items.Count} items and {answers.Count} answers.", nameof(answers));
        }

        var seen = new HashSet<BankItem>();
        var result = new List<(BankItem Item, bool Answer)>(Math.Min(items.Count, _items.Length));
        for (var i = 0; i < items.Count; i++)
        {
            var item = Find(items[i], nameof(items));
            if (!seen.Add(item))
            {
                throw new ArgumentException($"The item {MessageText.Describe(item.Name)} appears twice.", nameof(items));
            }

            var answer = answers[i];
            if (answer is not (0 or 1))
            {
                throw new ArgumentException(
                    $"The answer to {MessageText.Describe(item.Name)} is {answer}. Use 1 for a yes and 0 for a no.",
                    nameof(answers));
            }

            result.Add((item, answer == 1));
        }

        return result;
    }

    /// <summary>Finds each item of the answers in the bank.</summary>
    internal BankItem[] FindItems(ItemResponses responses) =>
        [.. responses.Items.Select(item => Find(item, nameof(responses)))];

    internal static void AddAnswers(AbilityLikelihood likelihood, BankItem[] items, ItemResponses responses, int person)
    {
        var (places, answers) = responses.GetAnswers(person);
        for (var i = 0; i < places.Length; i++)
        {
            likelihood.Add(items[places.Span[i]], answers.Span[i]);
        }
    }

    internal AbilityScore Score(AbilityLikelihood likelihood, ScoreMethod method, CancellationToken cancellationToken)
    {
        var (value, error) = AbilityEstimator.Estimate(likelihood, Prior, method, cancellationToken);
        return new AbilityScore(value, error, method, likelihood.Count);
    }

    private static (string[] Names, double[] First, double[] Second) Read(IEnumerable<string> items,
        IEnumerable<double> first, IEnumerable<double> second,
        [CallerArgumentExpression(nameof(first))] string firstName = "",
        [CallerArgumentExpression(nameof(second))] string secondName = "")
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(first, firstName);
        ArgumentNullException.ThrowIfNull(second, secondName);
        string[] names = [.. items];
        double[] firstValues = [.. first];
        double[] secondValues = [.. second];
        CheckLength(names, firstValues, firstName);
        CheckLength(names, secondValues, secondName);
        return (names, firstValues, secondValues);
    }

    private static ItemBank Create(string[] names, double[] discrimination, double[] difficulty, string parameter)
    {
        if (names.Length == 0)
        {
            throw new ArgumentException("A bank needs at least one item.", parameter);
        }

        var items = new BankItem[names.Length];
        var byName = new Dictionary<string, BankItem>(names.Length, StringComparer.Ordinal);
        for (var i = 0; i < items.Length; i++)
        {
            if (string.IsNullOrEmpty(names[i]))
            {
                throw new ArgumentException($"The name of the item at place {i} is missing or empty.", parameter);
            }

            items[i] = new BankItem(names[i], discrimination[i], difficulty[i], i);
            if (!byName.TryAdd(names[i], items[i]))
            {
                throw new ArgumentException($"Two items are called {MessageText.Describe(names[i])}.", parameter);
            }
        }

        return new ItemBank(ImmutableCollectionsMarshal.AsImmutableArray(items), byName, AbilityPrior.StandardNormal);
    }

    /// <summary>
    /// Puts a converted value back on a limit that it passed only by rounding, so that a bank at a limit can go to another
    /// form and back.
    /// </summary>
    private static double Settle(double value, double minimum, double maximum)
    {
        const double Rounding = 1e-12;
        var nearest = Math.Clamp(value, minimum, maximum);
        return Math.Abs(value - nearest) <= Rounding * Math.Abs(nearest) ? nearest : value;
    }

    private static void CheckLength(string[] names, double[] values, string parameter)
    {
        if (values.Length != names.Length)
        {
            throw new ArgumentException($"There are {names.Length} items and {values.Length} values.", parameter);
        }
    }

    private static void CheckMethod(ScoreMethod method)
    {
        if (method is not (ScoreMethod.PosteriorMean or ScoreMethod.PosteriorMode or ScoreMethod.WeightedLikelihood
            or ScoreMethod.MaximumLikelihood))
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "The method is not known.");
        }
    }

    internal static bool IsDiscrimination(double value) => value is >= MinimumDiscrimination and <= MaximumDiscrimination;

    internal static bool IsDifficulty(double value) => Math.Abs(value) <= MaximumDifficulty;

    private static void CheckDiscrimination(string name, double given, double discrimination, string parameter)
    {
        if (!IsDiscrimination(discrimination))
        {
            throw new ArgumentOutOfRangeException(parameter, given, discrimination < 0
                ? $"The discrimination of {MessageText.Describe(name)} is negative. Its answers may be coded the wrong way round."
                : $"The discrimination of {MessageText.Describe(name)} must be {DiscriminationLimits}.");
        }
    }

    private static void CheckDifficulty(string name, double given, double difficulty, string parameter)
    {
        if (!IsDifficulty(difficulty))
        {
            throw new ArgumentOutOfRangeException(parameter, given,
                $"The difficulty of {MessageText.Describe(name)} in the bank must be {DifficultyLimits}.");
        }
    }

    internal BankItem Find(string? name, string parameter)
    {
        return name is not null && _byName.TryGetValue(name, out var item)
            ? item
            : throw new ArgumentException($"The item {MessageText.Describe(name)} is not in the bank.", parameter);
    }

    private double DrawAbility(Philox random)
    {
        if (Prior.Bend is { } bend)
        {
            return Prior.Means[0] + Prior.Deviations[0] * bend.Sample(random);
        }

        var weights = Prior.Weights;
        var curve = 0;
        if (weights.Length > 1)
        {
            // Rounding can leave the sum of the weights just below the draw. The last curve then takes it.
            var left = random.NextDouble();
            while (curve < weights.Length - 1 && left >= weights[curve])
            {
                left -= weights[curve];
                curve++;
            }
        }

        return Prior.Means[curve] + Prior.Deviations[curve] * NormalDistribution.Standard.Sample(random);
    }
}
