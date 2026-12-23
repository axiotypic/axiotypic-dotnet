// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Common values of some universal morphological features
/// (<see href="https://universaldependencies.org/u/feat/index.html"/>).
/// </summary>
/// <remarks>For any other value, create an <see cref="AlphaNumericCode"/>.</remarks>
public static class UniversalFeatureValues
{
    /// <summary>
    /// <c>Prs</c>: personal or possessive personal pronoun or determiner.
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalPersonal = new("Prs");

    /// <summary>
    /// <c>Rcp</c>: reciprocal pronoun
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalReciprocal = new("Rcp");

    /// <inheritdoc cref="PronominalReciprocal"/>
    [Obsolete("Use PronominalReciprocal instead.")]
    public static readonly AlphaNumericCode PronominalRecipricol = PronominalReciprocal;

    /// <summary>
    /// <c>Art</c>: article
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalArticle = new("Art");

    /// <summary>
    /// <c>Int</c>: interrogative pronoun, determiner, numeral or adverb
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalInterrogative = new("Int");

    /// <summary>
    /// <c>Rel</c>: relative pronoun, determiner, numeral or adverb
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalRelative = new("Rel");

    /// <summary>
    /// <c>Exc</c>: exclamative determiner
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalExclamative = new("Exc");

    /// <summary>
    /// <c>Dem</c>: demonstrative pronoun, determiner, numeral or adverb
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalDemonstrative = new("Dem");

    /// <summary>
    /// <c>Emp</c>: emphatic determiner
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalEmphatic = new("Emp");

    /// <summary>
    /// <c>Tot</c>: total (collective) pronoun, determiner or adverb
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalTotal = new("Tot");

    /// <summary>
    /// <c>Neg</c>: negative pronoun, determiner or adverb
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalNegative = new("Neg");

    /// <summary>
    /// <c>Ind</c>: indefinite pronoun, determiner, numeral or adverb
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/PronType.html"><c>PronType</c>: pronominal type</see>
    /// </remarks>
    public static readonly AlphaNumericCode PronominalIndefinite = new("Ind");

    /// <summary>
    /// <c>Fin</c>: finite verb
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/VerbForm.html">
    /// <c>VerbForm</c>: form of verb or deverbative</see>
    /// </remarks>
    public static readonly AlphaNumericCode VerbFormFinite = new("Fin");

    /// <summary>
    /// <c>Inf</c>: infinitive
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/VerbForm.html">
    /// <c>VerbForm</c>: form of verb or deverbative</see>
    /// </remarks>
    public static readonly AlphaNumericCode VerbFormInfinitive = new("Inf");

    /// <summary>
    /// <c>Part</c>: participle, verbal adjective
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/VerbForm.html">
    /// <c>VerbForm</c>: form of verb or deverbative</see>
    /// </remarks>
    public static readonly AlphaNumericCode VerbFormParticiple = new("Part");

    /// <summary>
    /// <c>Conv</c>: converb, transgressive, adverbial participle, verbal adverb
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/VerbForm.html">
    /// <c>VerbForm</c>: form of verb or deverbative</see>
    /// </remarks>
    public static readonly AlphaNumericCode VerbFormConverb = new("Conv");

    /// <summary>
    /// <c>Past</c>: past tense / preterite / aorist
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Tense.html"><c>Tense</c>: tense</see>
    /// </remarks>
    public static readonly AlphaNumericCode TensePast = new("Past");

    /// <summary>
    /// <c>Pres</c>: present / non-past tense / aorist
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Tense.html"><c>Tense</c>: tense</see>
    /// </remarks>
    public static readonly AlphaNumericCode TensePresent = new("Pres");

    /// <summary>
    /// <c>Fut</c>: future tense
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Tense.html"><c>Tense</c>: tense</see>
    /// </remarks>
    public static readonly AlphaNumericCode TenseFuture = new("Fut");

    /// <summary>
    /// <c>Imp</c>: imperfect
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Tense.html"><c>Tense</c>: tense</see>
    /// </remarks>
    public static readonly AlphaNumericCode TenseImperfect = new("Imp");

    /// <summary>
    /// <c>Pqp</c>: pluperfect
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Tense.html"><c>Tense</c>: tense</see>
    /// </remarks>
    public static readonly AlphaNumericCode TensePluperfect = new("Pqp");

    /// <summary>
    /// <c>Sing</c>: singular number
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Number.html"><c>Number</c>: number</see>
    /// </remarks>
    public static readonly AlphaNumericCode NumberSingular = new("Sing");

    /// <summary>
    /// <c>Plur</c>: plural number
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Number.html"><c>Number</c>: number</see>
    /// </remarks>
    public static readonly AlphaNumericCode NumberPlural = new("Plur");

    /// <summary>
    /// <c>Dual</c>: dual number
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Number.html"><c>Number</c>: number</see>
    /// </remarks>
    public static readonly AlphaNumericCode NumberDual = new("Dual");

    /// <summary>
    /// <c>Tri</c>: trial number
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Number.html"><c>Number</c>: number</see>
    /// </remarks>
    public static readonly AlphaNumericCode NumberTrial = new("Tri");

    /// <summary>
    /// <c>Card</c>: cardinal number or corresponding interrogative / relative / indefinite / demonstrative word
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/NumType.html"><c>NumType</c>: numeral type</see>
    /// </remarks>
    public static readonly AlphaNumericCode NumeralTypeCardinal = new("Card");

    /// <summary>
    /// <c>Ord</c>: ordinal number or corresponding interrogative / relative / indefinite / demonstrative word
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/NumType.html"><c>NumType</c>: numeral type</see>
    /// </remarks>
    public static readonly AlphaNumericCode NumeralTypeOrdinal = new("Ord");

    /// <summary>
    /// <c>Mult</c>: multiplicative numeral or corresponding interrogative / relative / indefinite / demonstrative word
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/NumType.html"><c>NumType</c>: numeral type</see>
    /// </remarks>
    public static readonly AlphaNumericCode NumeralTypeMultiplicative = new("Mult");

    /// <summary>
    /// <c>Frac</c>: fraction
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/NumType.html"><c>NumType</c>: numeral type</see>
    /// </remarks>
    public static readonly AlphaNumericCode NumeralTypeFraction = new("Frac");

    /// <summary>
    /// <c>Yes</c>: it is possessive
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Poss.html"><c>Poss</c>: possessive</see>
    /// </remarks>
    public static readonly AlphaNumericCode PossessiveYes = new("Yes");

    /// <summary>
    /// <c>0</c>: zero person
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Person.html"><c>Person</c>: person</see>
    /// </remarks>
    public static readonly AlphaNumericCode PersonZero = new("0");

    /// <summary>
    /// <c>1</c>: first person
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Person.html"><c>Person</c>: person</see>
    /// </remarks>
    public static readonly AlphaNumericCode PersonFirst = new("1");

    /// <summary>
    /// <c>2</c>: second person
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Person.html"><c>Person</c>: person</see>
    /// </remarks>
    public static readonly AlphaNumericCode PersonSecond = new("2");

    /// <summary>
    /// <c>3</c>: third person
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Person.html"><c>Person</c>: person</see>
    /// </remarks>
    public static readonly AlphaNumericCode PersonThird = new("3");

    /// <summary>
    /// <c>4</c>: fourth person
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Person.html"><c>Person</c>: person</see>
    /// </remarks>
    public static readonly AlphaNumericCode PersonFourth = new("4");

    /// <summary>
    /// <c>Pos</c>: positive, first degree
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Degree.html"><c>Degree</c>: degree</see>
    /// </remarks>
    public static readonly AlphaNumericCode DegreePositive = new("Pos");

    /// <summary>
    /// <c>Equ</c>: equative
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Degree.html"><c>Degree</c>: degree</see>
    /// </remarks>
    public static readonly AlphaNumericCode DegreeEquative = new("Equ");

    /// <summary>
    /// <c>Cmp</c>: comparative, second degree
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Degree.html"><c>Degree</c>: degree</see>
    /// </remarks>
    public static readonly AlphaNumericCode DegreeComparative = new("Cmp");

    /// <summary>
    /// <c>Sup</c>: superlative, third degree
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Degree.html"><c>Degree</c>: degree</see>
    /// </remarks>
    public static readonly AlphaNumericCode DegreeSuperlative = new("Sup");

    /// <summary>
    /// <c>Nom</c>: nominative / direct
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Case.html"><c>Case</c>: case</see>
    /// </remarks>
    public static readonly AlphaNumericCode CaseNominative = new("Nom");

    /// <summary>
    /// <c>Acc</c>: accusative / oblique
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Case.html"><c>Case</c>: case</see>
    /// </remarks>
    public static readonly AlphaNumericCode CaseAccusative = new("Acc");

    /// <summary>
    /// <c>Abs</c>: absolutive
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Case.html"><c>Case</c>: case</see>
    /// </remarks>
    public static readonly AlphaNumericCode CaseAbsolutive = new("Abs");

    /// <summary>
    /// <c>Ind</c>: indicative or realis
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Mood.html"><c>Mood</c>: mood</see>
    /// </remarks>
    public static readonly AlphaNumericCode MoodIndicative = new("Ind");

    /// <summary>
    /// <c>Imp</c>: imperative
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Mood.html"><c>Mood</c>: mood</see>
    /// </remarks>
    public static readonly AlphaNumericCode MoodImperative = new("Imp");

    /// <summary>
    /// <c>Cnd</c>: conditional
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Mood.html"><c>Mood</c>: mood</see>
    /// </remarks>
    public static readonly AlphaNumericCode MoodConditional = new("Cnd");

    /// <summary>
    /// <c>Pot</c>: potential
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Mood.html"><c>Mood</c>: mood</see>
    /// </remarks>
    public static readonly AlphaNumericCode MoodPotential = new("Pot");

    /// <summary>
    /// <c>Sub</c>: subjunctive / conjunctive
    /// </summary>
    /// <remarks>
    /// See <see href="https://universaldependencies.org/u/feat/Mood.html"><c>Mood</c>: mood</see>
    /// </remarks>
    public static readonly AlphaNumericCode MoodSubjunctive = new("Sub");

    /// <inheritdoc cref="MoodSubjunctive"/>
    [Obsolete("Use MoodSubjunctive instead.")]
    public static readonly AlphaNumericCode MoodSubjective = MoodSubjunctive;
}
