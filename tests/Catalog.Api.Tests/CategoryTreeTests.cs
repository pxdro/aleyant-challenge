using Catalog.Api.Catalog;
using Catalog.Api.Infrastructure;

namespace Catalog.Api.Tests;

public sealed class CategoryTreeTests
{
    [Fact]
    public void ExpandBranches_OverlapMissingAndMultipleRoots_ReturnsUniqueReachableIds()
    {
        var first = New("First");
        var child = New("Child", first.Id);
        var grandchild = New("Grandchild", child.Id);
        var second = New("Second");
        var excluded = New("Excluded");
        var tree = new CategoryTree([first, child, grandchild, second, excluded]);

        Assert.Equal(new[] { first.Id, child.Id, grandchild.Id, second.Id }.Order(),
            tree.ExpandBranches([first.Id, child.Id, second.Id, Guid.NewGuid()]).Order());
    }

    [Fact]
    public void ValidatePlacement_SubtreeWouldCrossBoundary_RejectsMoveAtLevelNine()
    {
        var roots = new List<Category>();
        for (var level = 1; level <= 9; level++)
        {
            roots.Add(New($"Level {level}", roots.LastOrDefault()?.Id));
        }

        var moved = New("Moved");
        var tree = new CategoryTree([.. roots, moved, New("Descendant", moved.Id)]);
        tree.ValidatePlacement(moved.Id, roots[7].Id);
        tree.ValidatePlacement(null, roots[8].Id);
        Assert.Equal("category_depth_exceeded",
            Assert.Throws<ApiProblem>(() => tree.ValidatePlacement(moved.Id, roots[8].Id)).Code);
        Assert.Equal("category_cycle", Assert.Throws<ApiProblem>(() => tree.ValidatePlacement(moved.Id, moved.Id)).Code);
    }

    private static Category New(string name, Guid? parent = null) => new(Guid.NewGuid(), name, parent);
}
