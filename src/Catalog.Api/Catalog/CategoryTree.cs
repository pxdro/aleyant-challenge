using Catalog.Api.Infrastructure;

namespace Catalog.Api.Catalog;

internal sealed class CategoryTree
{
    private const int MaxLevels = 10;
    private readonly Dictionary<Guid, Guid?> _parents;
    private readonly ILookup<Guid, Guid> _children;

    public CategoryTree(IEnumerable<Category> categories)
    {
        _parents = categories.ToDictionary(category => category.Id, category => category.ParentId);
        _children = _parents.Where(row => row.Value.HasValue)
            .ToLookup(row => row.Value!.Value, row => row.Key);
    }

    public void ValidatePlacement(Guid? subject, Guid? parent)
    {
        var parentDepth = 0;
        for (var ancestor = parent; ancestor.HasValue; parentDepth++)
        {
            if (ancestor == subject)
            {
                throw ApiProblem.Conflict("category_cycle", "A category cannot move within its own branch.");
            }

            if (!_parents.TryGetValue(ancestor.Value, out ancestor))
            {
                throw ApiProblem.Missing("The destination category does not exist.");
            }
        }

        var height = subject is { } id ? Height(id) : 1;
        if (parentDepth + height > MaxLevels)
        {
            throw ApiProblem.Conflict("category_depth_exceeded", $"The category tree can have at most {MaxLevels} levels.");
        }
    }

    public HashSet<Guid> ExpandBranches(IEnumerable<Guid> selected)
    {
        var matches = new HashSet<Guid>();
        var pending = new Stack<Guid>(selected.Where(_parents.ContainsKey));
        while (pending.TryPop(out var id))
        {
            if (matches.Add(id))
            {
                foreach (var child in _children[id])
                {
                    pending.Push(child);
                }
            }
        }

        return matches;
    }

    private int Height(Guid id) => _children[id].Select(Height).DefaultIfEmpty(0).Max() + 1;
}
