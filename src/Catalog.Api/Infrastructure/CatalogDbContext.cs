using Catalog.Api.Accounts;
using Catalog.Api.Catalog;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Infrastructure;

internal sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options)
    : IdentityDbContext<Account, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<CreationReceipt> CreationReceipts => Set<CreationReceipt>();
    public DbSet<BootstrapMarker> BootstrapMarkers => Set<BootstrapMarker>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        model.Entity<Category>(category =>
        {
            category.Property(row => row.Name).HasMaxLength(CatalogFields.NameLimit)
                .UseCollation("Latin1_General_100_CI_AS_SC");
            category.HasIndex(row => row.Name).IsUnique();
            category.HasOne<Category>().WithMany().HasForeignKey(row => row.ParentId)
                .OnDelete(DeleteBehavior.ClientNoAction);
        });

        model.Entity<Product>(product =>
        {
            product.Property(row => row.Name).HasMaxLength(CatalogFields.NameLimit);
            product.Property(row => row.Description).HasMaxLength(CatalogFields.DescriptionLimit);
            product.Property(row => row.PriceRange).HasMaxLength(CatalogFields.PriceRangeLimit);
            product.Property(row => row.ImageUrl).HasMaxLength(CatalogFields.ImageUrlLimit);
            product.HasOne<Category>().WithMany().HasForeignKey(row => row.CategoryId)
                .OnDelete(DeleteBehavior.ClientNoAction);
        });

        model.Entity<CreationReceipt>(receipt =>
        {
            receipt.HasKey(row => new { row.Kind, row.RequestId });
            receipt.Property(row => row.Fingerprint).HasMaxLength(32).IsFixedLength();
        });

        model.Entity<BootstrapMarker>().Property(row => row.Id).HasMaxLength(64);
        AccountRoles.AddSeedRoles(model);
        CatalogSeed.AddTo(model);
    }
}
