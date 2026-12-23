// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing.Tests;

/// <summary>
/// A small EF Core model and the SQL project model that matches it, for each test to change one side of.
/// </summary>
internal static class ShopModel
{
    /// <summary>Builds the relational model of <see cref="Configure"/>, then <paramref name="change"/>.</summary>
    public static IRelationalModel Ef(Action<ModelBuilder>? change = null)
    {
        using var context = Context(change);
        return context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
    }

    /// <summary>A context with that model, which has no connection string.</summary>
    public static DbContext Context(Action<ModelBuilder>? change = null) => new ShopContext(builder =>
    {
        Configure(builder);
        change?.Invoke(builder);
    });

    /// <summary>The SQL project model matching <see cref="Configure"/>.</summary>
    public static ModelXmlBuilder Sql(
        TestColumn? reference = null,
        TestColumn? total = null,
        TestColumn? note = null,
        bool orderIdIsIdentity = true,
        string[]? orderKey = null,
        bool customerForeignKey = true,
        int? customerDeleteAction = 1,
        TestColumn? version = null)
    {
        var sql = new ModelXmlBuilder()
            .Table("shop.customer",
                new TestColumn("id") { IsIdentity = true },
                new TestColumn("name", "varchar") { Length = 100 })
            .PrimaryKey("shop.customer", "id")
            .Table("shop.order",
                [
                    new TestColumn("id") { IsIdentity = orderIdIsIdentity },
                    reference ?? new TestColumn("reference", "varchar") { Length = 20 },
                    total ?? new TestColumn("total", "decimal") { Precision = 9, Scale = 2 },
                    new TestColumn("placed", "datetimeoffset") { Scale = 7 },
                    new TestColumn("customer_id"),
                    note ?? new TestColumn("note", "nvarchar") { IsMax = true, IsNullable = true },
                    .. version is null ? Array.Empty<TestColumn>() : [version],
                ]);

        if (orderKey is not [])
        {
            _ = sql.PrimaryKey("shop.order", orderKey ?? ["id"]);
        }

        return customerForeignKey
            ? sql.ForeignKey("shop.order", ["customer_id"], "shop.customer", ["id"], customerDeleteAction)
            : sql;
    }

    private static void Configure(ModelBuilder builder)
    {
        _ = builder.Entity<Customer>(customer =>
        {
            _ = customer.ToTable("customer", "shop");
            _ = customer.Property(c => c.Id).HasColumnName("id");
            _ = customer.Property(c => c.Name).HasColumnName("name").HasMaxLength(100).IsUnicode(false);
        });

        _ = builder.Entity<Order>(order =>
        {
            _ = order.ToTable("order", "shop");
            _ = order.Property(o => o.Id).HasColumnName("id");
            _ = order.Property(o => o.Reference).HasColumnName("reference").HasMaxLength(20).IsUnicode(false);
            _ = order.Property(o => o.Total).HasColumnName("total").HasPrecision(9, 2);
            _ = order.Property(o => o.Placed).HasColumnName("placed");
            _ = order.Property(o => o.CustomerId).HasColumnName("customer_id");
            _ = order.Property(o => o.Note).HasColumnName("note");
            _ = order.HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId);
        });
    }

    private sealed class ShopContext(Action<ModelBuilder> configure) : DbContext
    {
        public Action<ModelBuilder> Configuration { get; } = configure;

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            _ = optionsBuilder
                .UseSqlServer()
                .ReplaceService<IModelCacheKeyFactory, ConfigurationCacheKeyFactory>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder) => Configuration(modelBuilder);
    }

    /// <summary>Caches a model per configuration, since each test configures its own.</summary>
    private sealed class ConfigurationCacheKeyFactory : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => (((ShopContext)context).Configuration, designTime);
    }
}

/// <summary>A table with a list of tags, for each test to map the list its own way.</summary>
internal static class TaggedItems
{
    /// <summary>Maps <see cref="TaggedItem"/> to <c>shop.tagged_item</c>, and its tags with <paramref name="mapTags"/>.</summary>
    public static void Map(ModelBuilder ef, Action<EntityTypeBuilder<TaggedItem>> mapTags) =>
        ef.Entity<TaggedItem>(item =>
        {
            _ = item.ToTable("tagged_item", "shop");
            _ = item.Property(i => i.Id).HasColumnName("id");
            mapTags(item);
        });

    /// <summary>The shop's SQL project model with <c>shop.tagged_item</c>, its tags in a <c>json</c> column.</summary>
    public static ModelXmlBuilder Sql() => ShopModel.Sql()
        .Table("shop.tagged_item",
            new TestColumn("id") { IsIdentity = true },
            new TestColumn("tags", "json"))
        .PrimaryKey("shop.tagged_item", "id");
}

internal sealed class TaggedItem
{
    public int Id { get; set; }

    public List<string> Tags { get; set; } = [];
}

internal sealed class Customer
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

internal sealed class Account
{
    public int Id { get; set; }
}

internal sealed class Shelf
{
    public int Row { get; set; }

    public int Level { get; set; }
}

internal sealed class Box
{
    public int Id { get; set; }

    public int ShelfRow { get; set; }

    public int ShelfLevel { get; set; }
}

internal sealed class Order
{
    public int Id { get; set; }

    public string Reference { get; set; } = string.Empty;

    public decimal Total { get; set; }

    public DateTimeOffset Placed { get; set; }

    public int CustomerId { get; set; }

    public Customer Customer { get; set; } = null!;

    public string? Note { get; set; }
}

internal sealed class OrderSummary
{
    public int OrderId { get; set; }

    public string Reference { get; set; } = string.Empty;
}

internal abstract class Delivery
{
    public int Id { get; set; }
}

internal sealed class CourierDelivery : Delivery
{
    public bool Signed { get; set; }
}

internal sealed class PostalDelivery : Delivery
{
}

internal abstract class Refund
{
    public int Id { get; set; }
}

internal sealed class CardRefund : Refund
{
    public string? Currency { get; set; }
}

internal sealed class VoucherRefund : Refund
{
    public RefundValue Value { get; set; } = new();
}

internal sealed class RefundValue
{
    public string Currency { get; set; } = string.Empty;
}

internal abstract class Parcel
{
    public int Id { get; set; }

    public ParcelLabel? Label { get; set; }
}

internal sealed class StandardParcel : Parcel
{
    public string Service { get; set; } = string.Empty;
}

internal sealed class ParcelLabel
{
    public string? Text { get; set; }
}
