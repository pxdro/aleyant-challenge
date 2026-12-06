using System.Text.Json.Serialization;
using Catalog.Api.Infrastructure;

namespace Catalog.Api.Catalog;

internal sealed record Category(Guid Id, string Name, Guid? ParentId)
{
    public string Name { get; set; } = Name;
    public Guid? ParentId { get; set; } = ParentId;
}

internal sealed record Product(Guid Id, Guid CategoryId, string Name, string Description, string PriceRange, string? ImageUrl)
{
    public Guid CategoryId { get; set; } = CategoryId;
    public string Name { get; set; } = Name;
    public string Description { get; set; } = Description;
    public string PriceRange { get; set; } = PriceRange;
    public string? ImageUrl { get; set; } = ImageUrl;

    public void Update(ProductFields fields)
    {
        Name = fields.Name;
        Description = fields.Description;
        PriceRange = fields.PriceRange;
        ImageUrl = fields.ImageUrl;
    }
}

internal enum ResourceKind { Category, Product }

internal sealed record CreationReceipt(ResourceKind Kind, Guid RequestId, byte[] Fingerprint);

internal sealed record CreateCategory(Guid RequestId, string? Name, [property: JsonRequired] Guid? ParentId);
internal sealed record RenameCategory(string? Name);
internal sealed record MoveCategory([property: JsonRequired] Guid? ParentId);
internal sealed record CreateProduct(Guid RequestId, Guid CategoryId, string? Name,
    string? Description, string? PriceRange, [property: JsonRequired] string? ImageUrl);
internal sealed record EditProduct(string? Name, string? Description, string? PriceRange,
    [property: JsonRequired] string? ImageUrl);
internal sealed record MoveProduct(Guid CategoryId);
internal sealed record ProductFields(string Name, string Description, string PriceRange, string? ImageUrl);

internal static class CatalogFields
{
    public const int NameLimit = 160;
    public const int DescriptionLimit = 4000;
    public const int PriceRangeLimit = 120;
    public const int ImageUrlLimit = 2048;

    public static Guid Id(Guid id, string field) => id != Guid.Empty
        ? id
        : throw ApiProblem.Invalid($"{field} must be a non-empty UUID.");

    public static Guid? Parent(Guid? parentId) => parentId is { } id ? Id(id, "parentId") : null;

    public static string CategoryName(string? value) => Required(value, "name", NameLimit);

    public static ProductFields Product(string? name, string? description, string? priceRange, string? imageUrl)
    {
        imageUrl = imageUrl?.Trim();
        if (imageUrl is not null && (imageUrl.Length > ImageUrlLimit
            || !Uri.TryCreate(imageUrl, UriKind.Absolute, out var url)
            || url.Scheme is not ("http" or "https")
            || url.UserInfo.Length != 0))
        {
            throw ApiProblem.Invalid($"imageUrl must be an HTTP or HTTPS URL up to {ImageUrlLimit} characters, or null.");
        }

        return new ProductFields(Required(name, "name", NameLimit),
            Required(description, "description", DescriptionLimit),
            Required(priceRange, "priceRange", PriceRangeLimit), imageUrl);
    }

    private static string Required(string? value, string field, int limit)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: > 0 } && trimmed.Length <= limit
            ? trimmed
            : throw ApiProblem.Invalid($"{field} must have between 1 and {limit} characters.");
    }
}
