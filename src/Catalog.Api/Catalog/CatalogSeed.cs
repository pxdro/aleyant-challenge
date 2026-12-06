using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Catalog;

internal static class CatalogSeed
{
    public static void AddTo(ModelBuilder model)
    {
        model.Entity<Category>().HasData(
            new Category(new Guid("00000001-0000-0000-0000-000000000001"), "Print Products",
                null),
            new Category(new Guid("00000001-0000-0000-0000-000000000002"), "Business",
                new Guid("00000001-0000-0000-0000-000000000001")),
            new Category(new Guid("00000001-0000-0000-0000-000000000003"), "Business Essentials",
                new Guid("00000001-0000-0000-0000-000000000002")),
            new Category(new Guid("00000001-0000-0000-0000-000000000004"), "Marketing Materials",
                new Guid("00000001-0000-0000-0000-000000000002")),
            new Category(new Guid("00000001-0000-0000-0000-000000000005"), "Publishing & Custom",
                new Guid("00000001-0000-0000-0000-000000000001")),
            new Category(new Guid("00000001-0000-0000-0000-000000000006"), "Publishing & Stationery",
                new Guid("00000001-0000-0000-0000-000000000005")),
            new Category(new Guid("00000001-0000-0000-0000-000000000007"), "Specialty & Custom",
                new Guid("00000001-0000-0000-0000-000000000005")));

        model.Entity<Product>().HasData(
            new Product(new Guid("00000002-0000-0000-0000-000000000001"), new Guid("00000001-0000-0000-0000-000000000003"),
                "Business Cards", "Business cards in matte, gloss, or soft-touch finish.",
                "$15 - $100", "https://placehold.co/600x400/png?text=Business+Cards"),
            new Product(new Guid("00000002-0000-0000-0000-000000000002"), new Guid("00000001-0000-0000-0000-000000000003"),
                "Letterheads", "Custom letterheads with logo on professional stock.",
                "$25 - $150", "https://placehold.co/600x400/png?text=Letterheads"),
            new Product(new Guid("00000002-0000-0000-0000-000000000003"), new Guid("00000001-0000-0000-0000-000000000003"),
                "Envelopes", "Branded envelopes for correspondence and marketing.",
                "$20 - $120", "https://placehold.co/600x400/png?text=Envelopes"),
            new Product(new Guid("00000002-0000-0000-0000-000000000004"), new Guid("00000001-0000-0000-0000-000000000004"),
                "Flyers", "Full-color flyers for events, sales, and promos.",
                "$30 - $250", "https://placehold.co/600x400/png?text=Flyers"),
            new Product(new Guid("00000002-0000-0000-0000-000000000005"), new Guid("00000001-0000-0000-0000-000000000004"),
                "Brochures", "Tri-fold brochures with custom layouts and finishes.",
                "$40 - $300", "https://placehold.co/600x400/png?text=Brochures"),
            new Product(new Guid("00000002-0000-0000-0000-000000000006"), new Guid("00000001-0000-0000-0000-000000000004"),
                "Postcards", "Double-sided postcards for direct mail or handouts.",
                "$20 - $180", "https://placehold.co/600x400/png?text=Postcards"),
            new Product(new Guid("00000002-0000-0000-0000-000000000007"), new Guid("00000001-0000-0000-0000-000000000006"),
                "Books", "Perfect- or spiral-bound books, manuals, and guides.",
                "$100 - $1000", "https://placehold.co/600x400/png?text=Books"),
            new Product(new Guid("00000002-0000-0000-0000-000000000008"), new Guid("00000001-0000-0000-0000-000000000006"),
                "Journals", "Custom journals with lined or blank pages.",
                "$45 - $250", "https://placehold.co/600x400/png?text=Journals"),
            new Product(new Guid("00000002-0000-0000-0000-000000000009"), new Guid("00000001-0000-0000-0000-000000000006"),
                "Calendars", "Wall and desk calendars with custom branding.",
                "$30 - $220", "https://placehold.co/600x400/png?text=Calendars"),
            new Product(new Guid("00000002-0000-0000-0000-00000000000a"), new Guid("00000001-0000-0000-0000-000000000007"),
                "Certificates", "Award certificates on textured stock with foil.",
                "$20 - $80", "https://placehold.co/600x400/png?text=Certificates"),
            new Product(new Guid("00000002-0000-0000-0000-00000000000b"), new Guid("00000001-0000-0000-0000-000000000007"),
                "Wall Art", "Canvas and framed prints for interior decor.",
                "$60 - $300", "https://placehold.co/600x400/png?text=Wall+Art"));
    }
}
