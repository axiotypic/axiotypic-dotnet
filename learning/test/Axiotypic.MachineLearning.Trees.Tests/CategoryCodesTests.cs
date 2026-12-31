// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Trees;

public sealed class CategoryCodesTests
{
    [Fact]
    public void EachCategoryGetsItsPositionInTheOrder()
    {
        var categories = CategorySet.CreateOrdered("card", "cash", "voucher");
        string?[] values = ["cash", "card", "Card", null, "voucher"];
        Assert.Equal([1.0, 0, 3, double.NaN, 2], CategoryCodes.Encode(values, categories));
        Assert.Equal([0.0, double.NaN, 1], CategoryCodes.Encode<double>([1, double.NaN, 2], CategorySet.CreateOrdered(1.0)));

        // A read-only set is the kind that a series has.
        Assert.Equal([2.0], CategoryCodes.Encode<string>(["voucher"], categories.AsReadOnly()));
        Assert.Equal([1.0, 0, 2], CategoryCodes.Encode<int>([5, 70, 6], CategorySet.CreateOrdered(70, 5)));
        Assert.Empty(CategoryCodes.Encode<string>([], categories));
    }

    [Fact]
    public void ASetWithoutAnOrderFails()
    {
        CategorySet<string> categories = ["card", "cash"];
        Assert.Throws<ArgumentException>("categories", () => CategoryCodes.Encode<string>(["cash"], categories));
        Assert.Throws<ArgumentNullException>("categories", () => CategoryCodes.Encode<string>(["cash"], null!));
    }

    [Fact]
    public void ACategoryOutsideTheSetIsNewToAModel()
    {
        var categories = CategorySet.CreateOrdered("a", "b", "c");
        string[] values = ["a", "b", "c", "a", "b", "c"];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: new CategoryColumns([0], minRows: 1, shrinkage: 0));
        var model = tree.Fit(BoostedTreesTests.Column(CategoryCodes.Encode<string>(values, categories)), [10, 0, 10, 10, 0, 10],
            cancellationToken: TestContext.Current.CancellationToken);
        var later = BoostedTreesTests.Column(CategoryCodes.Encode<string>(["b", "d", null], categories));
        var predictions = model.Predict(later);
        Assert.Equal([0.0, 10, 10], predictions);
        Assert.Equal(1, model.CountNewCategories(later).RowCount);
    }
}
