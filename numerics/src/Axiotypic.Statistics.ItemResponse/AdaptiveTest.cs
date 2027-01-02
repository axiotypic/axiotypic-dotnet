// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>A test for one person, which chooses each item from the answers so far.</summary>
/// <remarks>
/// <para>
/// The next item is the one that gives the most information at the current score. If two give the same, it is the first of them
/// in the bank. So the same answers always lead to the same items.
/// </para>
/// <para>
/// The score is the mean of the posterior. It starts from <see cref="ItemBank.Prior"/>, and it is the score that
/// <see cref="ItemBank.ScorePerson"/> gives for the same answers. Its error treats the values of the items as exact. That
/// matters more here than in a fixed test, because the choice prefers items whose discrimination came out too high by chance.
/// </para>
/// <para>
/// This type holds only the state of one person. It has no clock, screen or storage. To continue later, save
/// <see cref="AnsweredItems"/> and <see cref="Answers"/>, and pass them to <see cref="Resume"/>. Use each instance on one thread
/// at a time. Several tests can share a bank.
/// </para>
/// </remarks>
public sealed class AdaptiveTest
{
    private readonly ItemBank _bank;
    private readonly AdaptiveTestOptions _options;
    private readonly BankItem[] _candidates;
    private readonly bool[] _isAnswered;
    private readonly AbilityLikelihood _likelihood;
    private readonly List<string> _items = [];
    private readonly List<int> _answers = [];

    /// <summary>Starts a test with no answers.</summary>
    /// <param name="bank">The items, and the prior that the score starts from.</param>
    /// <param name="options">
    /// When to stop, where to start and which items to leave out. Null uses the defaults, which ask every item.
    /// </param>
    /// <exception cref="ArgumentException">An excluded item is not in the bank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another option is outside its limits.</exception>
    public AdaptiveTest(ItemBank bank, AdaptiveTestOptions? options = null)
        : this(Check(bank), options ??= new(), AdaptiveTestOptions.FindCandidates(bank, options), [])
    {
    }

    /// <summary>Starts a test that can ask only some items.</summary>
    /// <param name="bank">The bank.</param>
    /// <param name="options">The options, which are already checked.</param>
    /// <param name="candidates">The items that it can ask, in the order of the bank.</param>
    /// <param name="answers">The answers so far.</param>
    /// <param name="buffers">Empty buffers for this test, or null to create them.</param>
    private AdaptiveTest(ItemBank bank, AdaptiveTestOptions options, BankItem[] candidates,
        List<(BankItem Item, bool Answer)> answers, ReplayBuffers? buffers = null)
    {
        _bank = bank;
        _options = options;
        _candidates = candidates;
        _isAnswered = buffers?.IsAnswered ?? new bool[bank.Items.Count];
        _likelihood = buffers?.Short ?? new AbilityLikelihood(bank.Items.Count);
        AnsweredItems = _items.AsReadOnly();
        Answers = _answers.AsReadOnly();
        foreach (var (item, answer) in answers)
        {
            Add(item, answer);
        }

        Score = bank.Score(_likelihood, ScoreMethod.PosteriorMean, CancellationToken.None);
        NextItem = Choose();
    }

    /// <summary>Gets the name of the item to ask next, or <see langword="null"/> if the test is over.</summary>
    public string? Next => NextItem?.Name;

    /// <summary>
    /// Gets the score from the answers so far. Without answers it is the mean of the prior, and its error is the standard
    /// deviation of the prior.
    /// </summary>
    public AbilityScore Score { get; private set; }

    /// <summary>Gets the names of the items that have an answer, in the order in which the answers came.</summary>
    /// <remarks>The list grows with each answer. To keep it as it is now, copy it.</remarks>
    public IReadOnlyList<string> AnsweredItems { get; }

    /// <summary>Gets the answer to each of <see cref="AnsweredItems"/>, 1 for a yes and 0 for a no.</summary>
    /// <remarks>The list grows with each answer. To keep it as it is now, copy it.</remarks>
    public IReadOnlyList<int> Answers { get; }

    private BankItem? NextItem { get; set; }

    /// <summary>Continues a test from saved answers.</summary>
    /// <remarks>
    /// With the same bank, options and answers in the same order, the next item and the score are those of the test that was saved.
    /// If the order differs, rounding can change the last digits of the score.
    /// </remarks>
    /// <param name="bank">The items, and the prior that the score starts from.</param>
    /// <param name="items">The items that have an answer, such as those from <see cref="AnsweredItems"/>.</param>
    /// <param name="answers">The answer to each of those items, 1 for a yes and 0 for a no.</param>
    /// <param name="options">When to stop, where to start and which items to leave out. Null uses the defaults.</param>
    /// <returns>The test. It keeps copies of the answers.</returns>
    /// <exception cref="ArgumentException">
    /// The lists differ in length, an item is not in the bank or appears twice, an answer is not 0 or 1, or an excluded item is
    /// not in the bank.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">Another option is outside its limits.</exception>
    public static AdaptiveTest Resume(ItemBank bank, IReadOnlyList<string> items, IReadOnlyList<int> answers,
        AdaptiveTestOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(bank);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(answers);
        options ??= new();

        return new AdaptiveTest(bank, options, AdaptiveTestOptions.FindCandidates(bank, options),
            bank.ReadAnswers(items, answers));
    }

    /// <summary>Tries the same rules on answers that already exist.</summary>
    /// <remarks>
    /// <para>
    /// Each person gets a test that can ask only the items that they answered. A missing answer never counts as a no. The result
    /// says how long the tests were, and how well their scores agree with the scores from all the answers.
    /// </para>
    /// <para>
    /// This does not show that the short test works. People can answer differently if they get fewer items in another order. To
    /// find out, let some people answer both forms.
    /// </para>
    /// <para>The result does not depend on the number of threads.</para>
    /// </remarks>
    /// <param name="bank">The items, and the prior that every score starts from.</param>
    /// <param name="responses">The answers. Every item in them must be in the bank.</param>
    /// <param name="options">When to stop, where to start and which items to leave out. Null uses the defaults.</param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the replay.</param>
    /// <returns>The short scores, and how they compare.</returns>
    /// <exception cref="ArgumentException">An item or an excluded item is not in the bank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Another option is outside its limits, or the number of threads is neither positive nor −1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static AdaptiveReplay Replay(ItemBank bank, ItemResponses responses, AdaptiveTestOptions? options = null,
        int maxDegreeOfParallelism = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bank);
        ArgumentNullException.ThrowIfNull(responses);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        options ??= new();
        var isCandidate = new bool[bank.Items.Count];
        foreach (var item in AdaptiveTestOptions.FindCandidates(bank, options))
        {
            isCandidate[item.Place] = true;
        }

        var items = bank.FindItems(responses);
        var people = responses.People.Count;
        var asked = new int[people][];
        var scores = new AbilityScore[people];
        var fullScores = new AbilityScore[people];
        ReplicateLoop.Run(people, maxDegreeOfParallelism, () => new ReplayBuffers(isCandidate.Length, items.Length), (person, buffers) =>
        {
            buffers.Full.Clear();
            ItemBank.AddAnswers(buffers.Full, items, responses, person);
            fullScores[person] = bank.Score(buffers.Full, ScoreMethod.PosteriorMean, cancellationToken);

            // The items that this person answered, each with its place among their answers.
            var (places, answers) = responses.GetAnswers(person);
            var found = new Dictionary<BankItem, int>(places.Length);
            for (var i = 0; i < places.Length; i++)
            {
                found.Add(items[places.Span[i]], i);
            }

            BankItem[] candidates = [.. found.Keys.Where(item => isCandidate[item.Place]).OrderBy(item => item.Place)];

            // The test reads only the flags of its candidates, so the rest can keep what an earlier person left.
            buffers.Short.Clear();
            foreach (var item in candidates)
            {
                buffers.IsAnswered[item.Place] = false;
            }

            var test = new AdaptiveTest(bank, options, candidates, [], buffers);
            var kept = new List<int>();
            while (test.NextItem is { } next)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var place = found[next];
                kept.Add(place);
                test.Record(next, answers.Span[place]);
            }

            asked[person] = [.. kept];
            scores[person] = test.Score;
        }, finish: null, progress: null, cancellationToken);

        return new AdaptiveReplay(bank, responses, responses.KeepAnswers(asked), isCandidate, scores, fullScores);
    }

    /// <summary>Takes an answer, and then finds the new score and the next item.</summary>
    /// <remarks>
    /// The item can be any in the bank that has no answer yet. So a test can start with items that you choose, and it can take
    /// an answer that the person gave elsewhere. An answer also counts if the item is excluded or the test is over.
    /// </remarks>
    /// <param name="item">The name of the item, such as <see cref="Next"/>.</param>
    /// <param name="answer">Whether the answer is a yes, or is correct.</param>
    /// <exception cref="ArgumentException">The item is not in the bank, or already has an answer.</exception>
    public void Record(string item, bool answer)
    {
        ArgumentNullException.ThrowIfNull(item);
        var found = _bank.Find(item, nameof(item));
        if (_isAnswered[found.Place])
        {
            throw new ArgumentException($"The item {MessageText.Describe(item)} already has an answer.", nameof(item));
        }

        Record(found, answer);
    }

    private static ItemBank Check(ItemBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);

        return bank;
    }

    private void Record(BankItem item, bool answer)
    {
        Add(item, answer);
        Score = _bank.Score(_likelihood, ScoreMethod.PosteriorMean, CancellationToken.None);
        NextItem = Choose();
    }

    private void Add(BankItem item, bool answer)
    {
        _isAnswered[item.Place] = true;
        _likelihood.Add(item, answer);
        _items.Add(item.Name);
        _answers.Add(answer ? 1 : 0);
    }

    private BankItem? Choose()
    {
        var count = _items.Count;
        if (count >= _options.MaximumItems || count >= _options.MinimumItems && Score.StandardError <= _options.StandardError)
        {
            return null;
        }

        var ability = count == 0 && _options.StartAbility is { } start ? start : Score.Value;
        BankItem? best = null;
        var most = double.NegativeInfinity;
        foreach (var item in _candidates)
        {
            if (_isAnswered[item.Place])
            {
                continue;
            }

            // Far from every item, the information itself would round to zero, and the first item would win by mistake.
            var information = item.GetLogInformation(ability);
            if (best is null || information > most)
            {
                (best, most) = (item, information);
            }
        }

        return best;
    }

    /// <summary>What a worker of a replay uses again for each person. A large bank then takes its memory once per worker.</summary>
    /// <param name="bankItems">The number of items in the bank.</param>
    /// <param name="answers">The most answers that one person can have.</param>
    private sealed class ReplayBuffers(int bankItems, int answers)
    {
        /// <summary>Gets all the answers of the person.</summary>
        public AbilityLikelihood Full { get; } = new(answers);

        /// <summary>Gets the answers that the short test used.</summary>
        public AbilityLikelihood Short { get; } = new(answers);

        /// <summary>Gets whether each item of the bank has an answer in the short test.</summary>
        public bool[] IsAnswered { get; } = new bool[bankItems];
    }
}
