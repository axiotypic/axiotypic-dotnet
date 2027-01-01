// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore.Tests;

public sealed class PersistenceTests
{
    [Fact]
    public void StoredAnnotationsSupportQueriesAndRoundTripThroughSqlite()
    {
        using var context = new AnnotationContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        var row = CreateAnnotation();
        context.Add(row);
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var read = context.Set<Annotation>().Single(a => a.Index == row.Index && a.Text == row.Text);
        Assert.Equal(row.Index, read.Index);
        Assert.Equal(row.Text, read.Text);
        Assert.Equal(row.Pos, read.Pos);
        Assert.Equal(row.TreebankPos, read.TreebankPos);
        Assert.Equal(row.UniversalPos, read.UniversalPos);
        Assert.Equal(row.Relation, read.Relation);
        Assert.Equal(row.Attributes, read.Attributes);
        Assert.Equal(row.Features, read.Features);
        Assert.Equal(row.Sentence, read.Sentence);
        Assert.Null(read.OptionalToken);
        Assert.Null(read.OptionalSentence);
    }

    [Theory]
    [InlineData(nameof(Annotation.Index))]
    [InlineData(nameof(Annotation.Text))]
    [InlineData(nameof(Annotation.Pos))]
    [InlineData(nameof(Annotation.TreebankPos))]
    [InlineData(nameof(Annotation.UniversalPos))]
    [InlineData(nameof(Annotation.Relation))]
    [InlineData(nameof(Annotation.OptionalToken))]
    public void SaveChangesRefusesADefaultThatCouldNotBeRead(string name)
    {
        using var context = new AnnotationContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();

        var property = context.Add(CreateAnnotation()).Property(name);
        var type = property.Metadata.ClrType;
        property.CurrentValue = Activator.CreateInstance(Nullable.GetUnderlyingType(type) ?? type);

        var exception = Assert.Throws<DbUpdateException>(() => context.SaveChanges());
        Assert.IsType<InvalidOperationException>(exception.InnerException);
        context.ChangeTracker.Clear();
        Assert.Empty(context.Set<Annotation>());
    }

    [Fact]
    public void SaveChangesPersistsReplacementCollectionsOnLoadedAnnotations()
    {
        using var context = new AnnotationContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        context.Add(CreateAnnotation());
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var loaded = context.Set<Annotation>().Single();
        Assert.Equal(0, context.SaveChanges());

        var token = Assert.Single(loaded.Sentence.Tokens);
        var word = Assert.Single(token.Words);
        var feature = WordFeature.ParseInvariant("Case=Nom");
        Assert.Throws<NotSupportedException>(() => ((ICollection<WordFeature>)word.Features).Add(feature));
        Assert.Equal(0, context.SaveChanges());

        loaded.Attributes = [.. loaded.Attributes, AttributeValue.ParseInvariant("Gloss=birds")];
        loaded.Features = [.. loaded.Features, feature];
        var updated = word with { Features = [.. word.Features, feature] };
        loaded.Sentence = loaded.Sentence with { Tokens = [token with { Words = [updated] }] };

        Assert.Equal(1, context.SaveChanges());
        Assert.Equal(0, context.SaveChanges());
        context.ChangeTracker.Clear();

        var saved = context.Set<Annotation>().Single();
        Assert.Equal("SpaceAfter=No|Gloss=birds", saved.Attributes.ToString());
        Assert.Equal("Number=Sing|Number[psor]=Plur|Case=Nom", saved.Features.ToString());
        Assert.Equal("Number=Plur|Case=Nom", saved.Sentence.Tokens[0].Words[0].Features.ToString());
    }

    [Fact]
    public void SaveChangesPersistsACopyOfALoadedSentenceWithOtherTokens()
    {
        using var context = new AnnotationContext();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        context.Add(CreateAnnotation());
        context.SaveChanges();
        context.ChangeTracker.Clear();

        var loaded = context.Set<Annotation>().Single();
        var token = Token.ParseInvariant("2\tfly\tfly\tVERB\t_\t_\t_\t_\t_\t_");
        Assert.Throws<NotSupportedException>(() => ((ICollection<Token>)loaded.Sentence.Tokens).Add(token));
        Assert.Equal(0, context.SaveChanges());

        var words = loaded.Sentence.Words.Count;
        loaded.Sentence = loaded.Sentence with { Tokens = [.. loaded.Sentence.Tokens, token] };
        Assert.Equal(1, context.SaveChanges());
        context.ChangeTracker.Clear();

        Assert.Equal(words + 1, context.Set<Annotation>().Single().Sentence.Words.Count);
    }

    private static Annotation CreateAnnotation()
    {
        return new Annotation
        {
            Index = new TokenIndex(2, 3),
            Text = new TokenText("can't"),
            Pos = new PosTag("NN"),
            TreebankPos = new TreebankPosTag("VBD"),
            UniversalPos = new UniversalPosTag("VERB"),
            Relation = UniversalRelationTag.ParseInvariant("nsubj"),
            Attributes = ReadOnlyAttributeValueCollection.ParseInvariant("SpaceAfter=No"),
            Features = ReadOnlyWordFeatureValueCollection.ParseInvariant("Number=Sing|Number[psor]=Plur"),
            Sentence = new Sentence
            {
                Text = "Birds",
                Tokens = [Token.ParseInvariant("1\tBirds\tbird\tNOUN\tNNS\tNumber=Plur\t0\troot\t_\t_")],
                Comments = []
            }
        };
    }

    private sealed class Annotation
    {
        public int Id { get; init; }
        public TokenIndex Index { get; init; }
        public TokenText Text { get; init; }
        public PosTag Pos { get; init; }
        public TreebankPosTag TreebankPos { get; init; }
        public UniversalPosTag UniversalPos { get; init; }
        public UniversalRelationTag Relation { get; init; }
        public required ReadOnlyAttributeValueCollection Attributes { get; set; }
        public required ReadOnlyWordFeatureValueCollection Features { get; set; }
        public required Sentence Sentence { get; set; }
        public TokenText? OptionalToken { get; init; }
        public Sentence? OptionalSentence { get; init; }
    }

    private sealed class AnnotationContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlite("Data Source=:memory:");
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<Annotation>();
            row.Property(a => a.Index).HasConversion(TokenIndexToStringConverter.Default);
            row.Property(a => a.Text).HasConversion(TokenTextToStringConverter.Default);
            row.Property(a => a.Pos).HasConversion(PosTagToStringConverter.Default);
            row.Property(a => a.TreebankPos).HasConversion(TreebankPosTagToStringConverter.Default);
            row.Property(a => a.UniversalPos).HasConversion(UniversalPosTagToStringConverter.Default);
            row.Property(a => a.Relation).HasConversion(UniversalRelationTagToStringConverter.Default);
            row.Property(a => a.Attributes).HasConversion(
                ReadOnlyAttributeValueCollectionToStringConverter.Default,
                ReadOnlyAttributeValueCollectionToStringConverter.Comparer);
            row.Property(a => a.Features).HasConversion(
                ReadOnlyWordFeatureValueCollectionToStringConverter.Default,
                ReadOnlyWordFeatureValueCollectionToStringConverter.Comparer);
            row.Property(a => a.Sentence).HasConversion(
                SentenceToJsonStringConverter.Default,
                SentenceToJsonStringConverter.Comparer);
            row.Property(a => a.OptionalToken).HasConversion(TokenTextToStringConverter.Default);
            row.Property(a => a.OptionalSentence!).HasConversion(
                SentenceToJsonStringConverter.Default,
                SentenceToJsonStringConverter.Comparer);
        }
    }
}
