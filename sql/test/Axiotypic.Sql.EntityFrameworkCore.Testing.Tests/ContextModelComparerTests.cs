// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing.Tests;

public class ContextModelComparerTests
{
    [Fact]
    public void A_matching_model_has_no_differences()
    {
        Assert.Empty(Compare(ShopModel.Sql()));
    }

    [Fact]
    public void A_table_the_SQL_project_lacks_is_missing()
    {
        var differences = Compare(ShopModel.Sql(), ef => ef.Entity<Customer>().ToTable("client", "shop"));

        Assert.Equal(
            [
                (ModelDifferenceRule.MissingTable, "shop.client"),
                (ModelDifferenceRule.ForeignKey, "shop.order(customer_id) -> shop.client(id)"),
            ],
            Keys(differences));
        Assert.Equal("EF references shop.client, SQL references shop.customer", differences[1].Detail);
    }

    [Fact]
    public void A_column_the_table_lacks_is_missing()
    {
        var differences = Compare(ShopModel.Sql(), ef => ef.Entity<Order>().Property(o => o.Note).HasColumnName("remarks"));

        Assert.Equal([(ModelDifferenceRule.MissingColumn, "shop.order.remarks")], Keys(differences));
    }

    [Fact]
    public void Different_base_types_differ_in_type()
    {
        var differences = Compare(ShopModel.Sql(total: new TestColumn("total", "int")));

        var difference = Assert.Single(differences);
        Assert.Equal((ModelDifferenceRule.ColumnType, "shop.order.total"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF decimal(9,2), SQL int", difference.Detail);
    }

    [Fact]
    public void A_Unicode_EF_string_over_a_non_Unicode_SQL_string_is_allowed()
    {
        Assert.Empty(Compare(ShopModel.Sql(), ef => ef.Entity<Order>().Property(o => o.Reference).IsUnicode()));
    }

    [Fact]
    public void A_non_Unicode_EF_string_over_a_Unicode_SQL_string_differs_in_type()
    {
        var differences = Compare(ShopModel.Sql(reference: new TestColumn("reference", "nvarchar") { Length = 20 }));

        Assert.Equal([(ModelDifferenceRule.ColumnType, "shop.order.reference")], Keys(differences));
    }

    [Fact]
    public void An_EF_max_string_over_SQL_json_is_allowed()
    {
        Assert.Empty(Compare(ShopModel.Sql(note: new TestColumn("note", "json") { IsNullable = true })));
    }

    [Fact]
    public void An_undeclared_EF_length_differs_from_a_declared_SQL_length()
    {
        var differences = Compare(ShopModel.Sql(note: new TestColumn("note", "nvarchar") { Length = 500, IsNullable = true }));

        var difference = Assert.Single(differences);
        Assert.Equal((ModelDifferenceRule.Length, "shop.order.note"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF nvarchar(max), SQL nvarchar(500)", difference.Detail);
    }

    [Fact]
    public void A_Unicode_EF_string_longer_than_4000_characters_is_compared_by_its_declared_length()
    {
        static ModelXmlBuilder Sql(int length) =>
            ShopModel.Sql(note: new TestColumn("note", "varchar") { Length = length, IsNullable = true });

        static void Declare(ModelBuilder ef) => _ = ef.Entity<Order>().Property(o => o.Note).HasMaxLength(8000);

        Assert.Empty(Compare(Sql(8000), Declare));

        var other = Assert.Single(Compare(Sql(6000), Declare));
        Assert.Equal((ModelDifferenceRule.Length, "EF nvarchar(8000), SQL varchar(6000)"), (other.Rule, other.Detail));

        var undeclared = Assert.Single(Compare(Sql(8000)));
        Assert.Equal((ModelDifferenceRule.Length, "EF nvarchar(max), SQL varchar(8000)"), (undeclared.Rule, undeclared.Detail));
    }

    [Fact]
    public void Fixed_and_variable_lengths_of_the_same_size_are_reported()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(reference: new TestColumn("reference", "char") { Length = 20 })));

        Assert.Equal((ModelDifferenceRule.FixedLength, "shop.order.reference"), (difference.Rule, difference.ObjectName));
    }

    [Fact]
    public void Different_decimal_scales_differ_in_precision()
    {
        var differences = Compare(ShopModel.Sql(total: new TestColumn("total", "decimal") { Precision = 9, Scale = 4 }));

        Assert.Equal([(ModelDifferenceRule.Precision, "shop.order.total")], Keys(differences));
    }

    [Fact]
    public void Different_nullability_differs()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(note: new TestColumn("note", "nvarchar") { IsMax = true })));

        Assert.Equal((ModelDifferenceRule.Nullability, "shop.order.note"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF null, SQL not null", difference.Detail);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_row_versions_nullability_is_not_compared(bool sqlAcceptsNull)
    {
        var differences = Compare(
            ShopModel.Sql(version: new TestColumn("version", "rowversion") { IsNullable = sqlAcceptsNull }),
            builder => builder.Entity<Order>().Property<byte[]?>("Version").HasColumnName("version").IsRowVersion());

        Assert.Empty(differences);
    }

    [Fact]
    public void A_null_column_with_a_not_null_check_is_required()
    {
        var reference = new TestColumn("reference", "varchar") { Length = 20, IsNullable = true };

        Assert.Equal(
            [(ModelDifferenceRule.Nullability, "shop.order.reference")],
            Keys(Compare(ShopModel.Sql(reference: reference))));
        Assert.Empty(Compare(ShopModel.Sql(reference: reference).Check("shop.order", "[reference] IS NOT NULL")));
    }

    [Fact]
    public void A_subtype_column_SQL_requires_with_a_default_matches()
    {
        static void MapDeliveries(ModelBuilder ef) => ef.Entity<Delivery>(delivery =>
        {
            _ = delivery.ToTable("delivery", "shop");
            _ = delivery.Property(d => d.Id).HasColumnName("id");
            _ = delivery.HasDiscriminator<byte>("kind")
                .HasValue<CourierDelivery>(1)
                .HasValue<PostalDelivery>(2);
            _ = ef.Entity<CourierDelivery>().Property(d => d.Signed).HasColumnName("signed");
        });

        static ModelXmlBuilder Sql() => ShopModel.Sql()
            .Table("shop.delivery",
                new TestColumn("id") { IsIdentity = true },
                new TestColumn("kind", "tinyint"),
                new TestColumn("signed", "bit"))
            .PrimaryKey("shop.delivery", "id");

        // Without the default, SQL would refuse a postal delivery, whose row EF Core writes no value for.
        Assert.Equal(
            [(ModelDifferenceRule.Nullability, "shop.delivery.signed")],
            Keys(Compare(Sql(), MapDeliveries)));
        Assert.Empty(Compare(Sql().Default("shop.delivery", "signed"), MapDeliveries));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_subtype_column_SQL_requires_without_a_default_matches_if_every_concrete_type_requires_it(
        bool cardRequiresCurrency)
    {
        void MapRefunds(ModelBuilder ef) => ef.Entity<Refund>(refund =>
        {
            _ = refund.ToTable("refund", "shop");
            _ = refund.Property(r => r.Id).HasColumnName("id");
            _ = refund.HasDiscriminator<byte>("kind")
                .HasValue<CardRefund>(1)
                .HasValue<VoucherRefund>(2);
            _ = ef.Entity<CardRefund>().Property(r => r.Currency).HasColumnName("currency")
                .HasMaxLength(3).IsUnicode(false).IsRequired(cardRequiresCurrency);

            // Through a complex property, as a money value maps its currency.
            _ = ef.Entity<VoucherRefund>().ComplexProperty(r => r.Value).Property(v => v.Currency)
                .HasColumnName("currency").HasMaxLength(3).IsUnicode(false);
        });

        var sql = ShopModel.Sql()
            .Table("shop.refund",
                new TestColumn("id") { IsIdentity = true },
                new TestColumn("kind", "tinyint"),
                new TestColumn("currency", "varchar") { Length = 3 })
            .PrimaryKey("shop.refund", "id");

        // An optional currency on one type would let EF Core write NULL, which SQL refuses.
        Assert.Equal(
            cardRequiresCurrency ? [] : [(ModelDifferenceRule.Nullability, "shop.refund.currency")],
            Keys(Compare(sql, MapRefunds)));
    }

    [Fact]
    public void A_subtype_column_is_compared_apart_from_an_owned_type_in_the_same_table()
    {
        static void MapParcels(ModelBuilder ef)
        {
            MapParcel(ef, label => label.Property(l => l.Text).HasColumnName("label_text"));
            _ = ef.Entity<StandardParcel>().Property(p => p.Service).HasColumnName("service").HasMaxLength(10).IsUnicode(false);
        }

        // Every parcel is a standard one, and needs a service. The label's row is that parcel's.
        Assert.Empty(Compare(
            ParcelSql(new TestColumn("label_text", "nvarchar") { IsMax = true, IsNullable = true }, new TestColumn("service", "varchar") { Length = 10 }),
            MapParcels));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_optional_object_stored_as_JSON_needs_a_column_that_accepts_NULL(bool sqlAcceptsNull)
    {
        // A default does not help, because EF Core writes NULL for a parcel without a label.
        var sql = ParcelSql(new TestColumn("label", "nvarchar") { IsMax = true, IsNullable = sqlAcceptsNull }).Default("shop.parcel", "label");

        Assert.Equal(sqlAcceptsNull ? [] : [(ModelDifferenceRule.Nullability, "shop.parcel.label")], Keys(Compare(sql, MapJsonLabel)));
    }

    private static void MapJsonLabel(ModelBuilder ef)
    {
        MapParcel(ef, label => label.ToJson("label"));
        _ = ef.Entity<StandardParcel>().Ignore(p => p.Service);
    }

    private static void MapParcel(ModelBuilder ef, Action<OwnedNavigationBuilder<Parcel, ParcelLabel>> label)
    {
        var parcel = ef.Entity<Parcel>();
        _ = parcel.ToTable("parcel", "shop");
        _ = parcel.Property(p => p.Id).HasColumnName("id");
        _ = parcel.HasDiscriminator<byte>("kind").HasValue<StandardParcel>(1);
        _ = parcel.OwnsOne(p => p.Label, label);
    }

    [Fact]
    public void An_owned_object_written_as_JSON_cannot_use_a_computed_column()
    {
        var differences = Compare(ParcelSql(new TestColumn("label") { IsComputed = true }), MapJsonLabel);

        Assert.Equal([(ModelDifferenceRule.Computed, "shop.parcel.label")], Keys(differences));
    }

    private static ModelXmlBuilder ParcelSql(params TestColumn[] columns) => ShopModel.Sql()
        .Table("shop.parcel", [new TestColumn("id") { IsIdentity = true }, new TestColumn("kind", "tinyint"), .. columns])
        .PrimaryKey("shop.parcel", "id");

    [Fact]
    public void A_computed_SQL_column_is_not_compared_by_type_or_nullability()
    {
        Assert.Empty(Compare(
            ShopModel.Sql(total: new TestColumn("total") { IsComputed = true }),
            ef => ef.Entity<Order>().Property(o => o.Total).HasComputedColumnSql("[id] * 2")));
    }

    [Fact]
    public void A_column_that_only_one_side_computes_is_reported()
    {
        static void Compute(ModelBuilder ef) => ef.Entity<Order>().Property(o => o.Total).HasComputedColumnSql("[id] * 2");
        static void OnlyRead(ModelBuilder ef) => ef.Entity<Order>().Property(o => o.Total).ValueGeneratedOnAddOrUpdate();
        var computed = ShopModel.Sql(total: new TestColumn("total") { IsComputed = true });

        // SQL Server would refuse each insert, and nothing would fill the other.
        Assert.Equal([new ModelDifference(ModelDifferenceRule.Computed, "shop.order.total", "EF writes it, SQL computed")], Compare(computed));
        Assert.Equal([new ModelDifference(ModelDifferenceRule.Computed, "shop.order.total", "EF computed, SQL not computed")], Compare(ShopModel.Sql(), Compute));
        Assert.Empty(Compare(computed, OnlyRead));
        Assert.Empty(Compare(computed, ef => ef.Entity<Order>().Property(o => o.Total).HasComputedColumnSql("[id] * 2")));
    }

    [Fact]
    public void A_computed_column_of_a_type_that_is_only_read_is_not_reported()
    {
        Assert.Empty(Compare(
            ShopModel.Sql().Table("shop.order_summary", new TestColumn("order_id"), new TestColumn("reference") { IsComputed = true }), MapSummary));
    }

    private static void MapSummary(ModelBuilder ef) => ef.Entity<OrderSummary>(summary =>
    {
        _ = summary.HasNoKey().ToTable("order_summary", "shop");
        _ = summary.Property(s => s.OrderId).HasColumnName("order_id");
        _ = summary.Property(s => s.Reference).HasColumnName("reference");
    });

    [Fact]
    public void A_keyless_mapping_never_inserts_so_it_can_omit_a_required_column()
    {
        var sql = ShopModel.Sql().Table("shop.order_summary", new TestColumn("order_id"),
            new TestColumn("reference", "nvarchar") { IsMax = true }, new TestColumn("extra"));

        Assert.Empty(Compare(sql, MapSummary));
    }

    [Fact]
    public void Identity_differs_when_SQL_does_not_generate_the_key()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(orderIdIsIdentity: false)));

        Assert.Equal((ModelDifferenceRule.Identity, "shop.order.id"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF identity, SQL not identity", difference.Detail);
    }

    [Theory]
    [InlineData(new string[0], "EF (id), SQL none")]
    [InlineData(new[] { "id", "customer_id" }, "EF (id), SQL (id, customer_id)")]
    public void Primary_keys_differ_by_their_columns(string[] sqlKey, string detail)
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(orderKey: sqlKey)));

        Assert.Equal((ModelDifferenceRule.PrimaryKey, "shop.order"), (difference.Rule, difference.ObjectName));
        Assert.Equal(detail, difference.Detail);
    }

    [Fact]
    public void An_EF_foreign_key_without_a_SQL_constraint_differs()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(customerForeignKey: false)));

        Assert.Equal((ModelDifferenceRule.ForeignKey, "shop.order(customer_id) -> shop.customer(id)"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF references shop.customer, no SQL constraint", difference.Detail);
    }

    [Fact]
    public void A_relationship_excluded_from_migrations_needs_no_SQL_constraint()
    {
        Assert.Empty(Compare(ShopModel.Sql(customerForeignKey: false), ExcludeCustomerForeignKey));
    }

    [Fact]
    public void An_excluded_relationship_leaves_a_constraint_to_another_table_unmodeled()
    {
        var differences = Compare(WithAccount(accountFirst: true, "shop.account"), ExcludeCustomerForeignKey);

        Assert.Equal([(ModelDifferenceRule.UnmodeledForeignKey, "shop.order(customer_id) -> shop.account(id)")], Keys(differences));
    }

    [Fact]
    public void An_excluded_relationship_leaves_a_constraint_to_another_principal_column_unmodeled()
    {
        var sql = ShopModel.Sql(customerForeignKey: false)
            .ForeignKey("shop.order", ["customer_id"], "shop.customer", ["legacy_id"]);

        Assert.Equal(
            [(ModelDifferenceRule.UnmodeledForeignKey, "shop.order(customer_id) -> shop.customer(legacy_id)")],
            Keys(Compare(sql, ExcludeCustomerForeignKey)));
    }

    [Fact]
    public void A_relationship_excluded_from_migrations_fails_when_SQL_constrains_it()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(), ExcludeCustomerForeignKey));

        Assert.Equal((ModelDifferenceRule.ForeignKey, "shop.order(customer_id) -> shop.customer(id)"), (difference.Rule, difference.ObjectName));
        Assert.Equal(
            "EF excludes the constraint to shop.customer from migrations, SQL references shop.customer",
            difference.Detail);
    }

    private static void ExcludeCustomerForeignKey(ModelBuilder ef) =>
        ef.Entity<Order>().HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId)
            .ExcludeForeignKeyFromMigrations();

    [Fact]
    public void A_list_configured_with_Property_is_a_scalar_collection_on_EF_Core_11()
    {
        var differences = Compare(TaggedItems.Sql(),
            ef => TaggedItems.Map(ef, item => item.Property(i => i.Tags).HasColumnName("tags")));

        var difference = Assert.Single(differences);
        Assert.Equal((ModelDifferenceRule.ScalarCollection, "shop.tagged_item.tags"), (difference.Rule, difference.ObjectName));
        Assert.StartsWith("EF maps TaggedItem.Tags as a JSON string", difference.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_primitive_collection_is_not_a_scalar_collection()
    {
        Assert.Empty(Compare(TaggedItems.Sql(),
            ef => TaggedItems.Map(ef, item => item.PrimitiveCollection(i => i.Tags).HasColumnName("tags"))));
    }

    [Fact]
    public void A_list_with_a_converter_the_model_configures_is_not_a_scalar_collection()
    {
        Assert.Empty(Compare(TaggedItems.Sql(), ef => TaggedItems.Map(ef, item => item.Property(i => i.Tags)
            .HasColumnName("tags")
            .HasConversion(
                tags => string.Join(',', tags),
                value => value.Split(',', StringSplitOptions.None).ToList(),
                new ValueComparer<List<string>>(
                    (first, second) => first!.SequenceEqual(second!),
                    tags => tags.Aggregate(0, (hash, tag) => HashCode.Combine(hash, tag)),
                    tags => tags.ToList())))));
    }

    [Fact]
    public void A_different_delete_behavior_is_reported()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(customerDeleteAction: null)));

        Assert.Equal((ModelDifferenceRule.DeleteBehavior, "shop.order(customer_id) -> shop.customer(id)"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF Cascade, SQL NoAction", difference.Detail);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public void Conflicting_delete_actions_are_reported_in_either_order(int first, int second)
    {
        var sql = ShopModel.Sql(customerForeignKey: false)
            .ForeignKey("shop.order", ["customer_id"], "shop.customer", ["id"], onDeleteAction: first)
            .ForeignKey("shop.order", ["customer_id"], "shop.customer", ["id"], onDeleteAction: second);

        var difference = Assert.Single(Compare(sql));

        Assert.Equal(ModelDifferenceRule.DeleteBehavior, difference.Rule);
        Assert.Equal("EF Cascade, SQL NoAction, Cascade", difference.Detail);
    }

    [Fact]
    public void A_SQL_foreign_key_EF_does_not_model_is_reported()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(), ef => ef.Entity<Order>().Ignore(o => o.Customer)));

        Assert.Equal((ModelDifferenceRule.UnmodeledForeignKey, "shop.order(customer_id) -> shop.customer(id)"), (difference.Rule, difference.ObjectName));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_foreign_keys_on_one_column_match_by_the_table_they_reference(bool accountFirst)
    {
        Assert.Empty(Compare(WithAccount(accountFirst, "shop.customer", "shop.account"), ReferenceAccount));
    }

    [Fact]
    public void Two_constraints_for_the_same_relationship_do_not_supply_a_missing_one()
    {
        var sql = WithAccount(accountFirst: false, "shop.account", "shop.account");

        var difference = Assert.Single(Compare(sql, ReferenceAccount));

        Assert.Equal((ModelDifferenceRule.ForeignKey, "shop.order(customer_id) -> shop.customer(id)"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF references shop.customer, no SQL constraint", difference.Detail);
    }

    [Fact]
    public void A_second_SQL_foreign_key_on_a_column_that_EF_does_not_model_is_reported()
    {
        var difference = Assert.Single(Compare(WithAccount(accountFirst: true, "shop.customer", "shop.account"), MapAccount));

        Assert.Equal((ModelDifferenceRule.UnmodeledForeignKey, "shop.order(customer_id) -> shop.account(id)"), (difference.Rule, difference.ObjectName));
        Assert.Contains("shop.account", difference.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_foreign_key_to_another_table_is_reported_once_beside_one_that_matches()
    {
        var difference = Assert.Single(Compare(WithAccount(accountFirst: true, "shop.customer", "shop.region"), ReferenceAccount));

        Assert.Equal((ModelDifferenceRule.ForeignKey, "shop.order(customer_id) -> shop.account(id)"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF references shop.account, SQL references shop.region", difference.Detail);
    }

    [Fact]
    public void A_foreign_key_that_SQL_lacks_is_not_compared_with_another_relationships()
    {
        var difference = Assert.Single(Compare(WithAccount(accountFirst: false, "shop.customer"), ReferenceAccount));

        Assert.Equal((ModelDifferenceRule.ForeignKey, "shop.order(customer_id) -> shop.account(id)"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF references shop.account, no SQL constraint", difference.Detail);
    }

    [Fact]
    public void A_foreign_key_to_another_column_of_the_same_table_differs()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql(customerForeignKey: false).ForeignKey("shop.order", ["customer_id"], "shop.customer", ["legacy_id"], onDeleteAction: 1)));

        Assert.Equal((ModelDifferenceRule.ForeignKey, "shop.order(customer_id) -> shop.customer(id)"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF references shop.customer(id), SQL references shop.customer(legacy_id)", difference.Detail);
    }

    [Theory]
    [InlineData("shelf_row, shelf_level", "row, level", null)]
    [InlineData("shelf_level, shelf_row", "level, row", null)]
    [InlineData("shelf_row, shelf_level", "level, row", "EF references shop.shelf(row, level), SQL references shop.shelf(level, row)")]
    [InlineData("shelf_level, shelf_row", "row, level", "EF references shop.shelf(row, level), SQL references shop.shelf(level, row)")]
    public void A_composite_foreign_key_matches_by_which_column_references_which(string columns, string principalColumns, string? expected)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(principalColumns);
        var sql = ShopModel.Sql()
            .Table("shop.shelf", new TestColumn("row"), new TestColumn("level"))
            .PrimaryKey("shop.shelf", "row", "level")
            .Table("shop.box", new TestColumn("id") { IsIdentity = true }, new TestColumn("shelf_row"), new TestColumn("shelf_level"))
            .PrimaryKey("shop.box", "id")
            .ForeignKey("shop.box", columns.Split(", "), "shop.shelf", principalColumns.Split(", "), onDeleteAction: 1);

        var differences = Compare(sql, MapShelves);

        Assert.Equal(expected is null ? [] : [expected], differences.Select(difference => difference.Detail));
        Assert.All(differences, difference =>
        {
            Assert.Equal(ModelDifferenceRule.ForeignKey, difference.Rule);
            Assert.Equal("shop.box(shelf_row, shelf_level) -> shop.shelf(row, level)", difference.ObjectName);
        });
    }

    private static void MapShelves(ModelBuilder ef)
    {
        _ = ef.Entity<Shelf>(shelf =>
        {
            _ = shelf.ToTable("shelf", "shop").HasKey(s => new { s.Row, s.Level });
            _ = shelf.Property(s => s.Row).HasColumnName("row");
            _ = shelf.Property(s => s.Level).HasColumnName("level");
        });
        _ = ef.Entity<Box>(box =>
        {
            _ = box.ToTable("box", "shop");
            _ = box.Property(b => b.Id).HasColumnName("id");
            _ = box.Property(b => b.ShelfRow).HasColumnName("shelf_row");
            _ = box.Property(b => b.ShelfLevel).HasColumnName("shelf_level");
            _ = box.HasOne<Shelf>().WithMany().HasForeignKey(b => new { b.ShelfRow, b.ShelfLevel });
        });
    }

    // The shop with shop.account, and a constraint on shop.order(customer_id) to each of the principals.
    private static ModelXmlBuilder WithAccount(bool accountFirst, params string[] principals)
    {
        var sql = ShopModel.Sql(customerForeignKey: false)
            .Table("shop.account", new TestColumn("id") { IsIdentity = true })
            .PrimaryKey("shop.account", "id")
            .Table("shop.region", new TestColumn("id"))
            .PrimaryKey("shop.region", "id");
        foreach (var principal in accountFirst ? principals.Reverse() : principals)
        {
            _ = sql.ForeignKey("shop.order", ["customer_id"], principal, ["id"], onDeleteAction: principal == "shop.customer" ? 1 : null);
        }

        return sql;
    }

    private static void MapAccount(ModelBuilder ef) => ef.Entity<Account>(account =>
    {
        _ = account.ToTable("account", "shop");
        _ = account.Property(a => a.Id).HasColumnName("id");
    });

    private static void ReferenceAccount(ModelBuilder ef)
    {
        MapAccount(ef);
        _ = ef.Entity<Order>().HasOne<Account>().WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.NoAction);
    }

    [Fact]
    public void A_required_SQL_column_EF_cannot_insert_is_reported()
    {
        var requiredNote = new TestColumn("note", "nvarchar") { IsMax = true };
        static void IgnoreNote(ModelBuilder ef) => ef.Entity<Order>().Ignore(o => o.Note);

        var difference = Assert.Single(Compare(ShopModel.Sql(note: requiredNote), IgnoreNote));

        Assert.Equal((ModelDifferenceRule.UnmappedRequiredColumn, "shop.order.note"), (difference.Rule, difference.ObjectName));
        Assert.Empty(Compare(ShopModel.Sql(note: requiredNote).Default("shop.order", "note"), IgnoreNote));
    }

    [Fact]
    public void A_view_and_its_columns_must_exist()
    {
        static void MapSummaryView(ModelBuilder ef) => ef.Entity<OrderSummary>(summary =>
        {
            _ = summary.HasNoKey().ToView("order_summary", "shop");
            _ = summary.Property(s => s.OrderId).HasColumnName("order_id");
            _ = summary.Property(s => s.Reference).HasColumnName("reference");
        });

        Assert.Equal(
            [(ModelDifferenceRule.MissingTable, "shop.order_summary")],
            Keys(Compare(ShopModel.Sql(), MapSummaryView)));
        Assert.Equal(
            [(ModelDifferenceRule.MissingColumn, "shop.order_summary.reference")],
            Keys(Compare(ShopModel.Sql().View("shop.order_summary", "order_id"), MapSummaryView)));
        Assert.Empty(Compare(ShopModel.Sql().View("shop.order_summary", "order_id", "reference"), MapSummaryView));
    }

    [Fact]
    public void An_EF_table_over_a_SQL_view_is_missing()
    {
        var difference = Assert.Single(Compare(ShopModel.Sql().View("shop.order_summary", "order_id", "reference"), MapSummary));

        Assert.Equal((ModelDifferenceRule.MissingTable, "shop.order_summary"), (difference.Rule, difference.ObjectName));
        Assert.Equal("EF table, SQL view", difference.Detail);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Names_compare_by_the_projects_collation(bool caseSensitive)
    {
        static void Capitalize(ModelBuilder ef)
        {
            _ = ef.Entity<Order>().ToTable("Order", "shop");
            _ = ef.Entity<Order>().Property(o => o.CustomerId).HasColumnName("Customer_Id");
        }

        var differences = Compare(ShopModel.Sql().CaseSensitive(caseSensitive), Capitalize);

        Assert.Equal(caseSensitive ? [(ModelDifferenceRule.MissingTable, "shop.Order")] : [], Keys(differences));
    }

    [Fact]
    public void A_dot_inside_a_table_name_is_distinct_from_a_dot_in_the_schema()
    {
        var document = ShopModel.Sql().ToDocument();
        foreach (var attribute in document.Descendants().Attributes("Name").Where(a => a.Value.StartsWith("[shop].[order]", StringComparison.Ordinal)))
        {
            attribute.Value = attribute.Value.Replace("[shop].[order]", "[shop].[online.order]", StringComparison.Ordinal);
        }

        var sql = SqlProjectSchema.Read(document);
        var same = ShopModel.Ef(ef => ef.Entity<Order>().ToTable("online.order", "shop"));
        var other = ShopModel.Ef(ef => ef.Entity<Order>().ToTable("order", "shop.online"));

        Assert.Empty(ContextModelComparer.Compare(same, sql));
        Assert.Equal([(ModelDifferenceRule.MissingTable, "[shop.online].order")], Keys(ContextModelComparer.Compare(other, sql)));
    }

    private static IReadOnlyList<ModelDifference> Compare(ModelXmlBuilder sql, Action<ModelBuilder>? ef = null) =>
        ContextModelComparer.Compare(ShopModel.Ef(ef), sql.Read());

    private static IEnumerable<(ModelDifferenceRule, string)> Keys(IEnumerable<ModelDifference> differences)
    {
        return differences.Select(difference => (difference.Rule, difference.ObjectName));
    }
}
