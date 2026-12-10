using e_commerce.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace e_commerce.Models.Data
{
    public class AppDbContext : IdentityDbContext<User, Role, Guid>
    {
        public AppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                if (entityType.BaseType == null)
                {
                    var idProperty = entityType.FindProperty("Id");
                    if (idProperty?.ClrType == typeof(Guid))
                    {
                        modelBuilder.Entity(entityType.ClrType)
                            .HasKey("Id");
                        modelBuilder.Entity(entityType.ClrType)
                            .Property<Guid>("Id")
                            .HasDefaultValueSql("gen_random_uuid()");
                    }
                }
            }

            // 1. Brand -> Product (One-to-Many)
            modelBuilder.Entity<Brand>()
                .HasMany(b => b.Products)
                .WithOne(p => p.Brand)
                .HasForeignKey(p => p.BrandId)
                .OnDelete(DeleteBehavior.Restrict);

            // 2. Category -> Product (One-to-Many)
            modelBuilder.Entity<Category>()
                .HasMany(c => c.Products)
                .WithOne(p => p.Category)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            // 3. ProductVariant -> Product (Many-to-One)
            modelBuilder.Entity<ProductVariant>()
                .HasOne(pv => pv.Product)
                .WithMany(p => p.Variants)
                .HasForeignKey(pv => pv.ProductId);

            // 4. ProductVariant -> OrderItem (One-to-Many)
            // Restrict: a variant that was ordered cannot be deleted (it is deactivated instead)
            modelBuilder.Entity<ProductVariant>()
                .HasMany(v => v.OrderItems)
                .WithOne(oi => oi.ProductVariant)
                .HasForeignKey(oi => oi.ProductVariantId)
                .OnDelete(DeleteBehavior.Restrict);

            // 5. ProductVariant -> CartItem (One-to-Many)
            // Cascade: deleting a variant removes it from carts
            modelBuilder.Entity<ProductVariant>()
                .HasMany(v => v.CartItems)
                .WithOne(ci => ci.ProductVariant)
                .HasForeignKey(ci => ci.ProductVariantId)
                .OnDelete(DeleteBehavior.Cascade);

            // 6. Product -> WhishItem (One-to-Many)
            modelBuilder.Entity<Product>()
                .HasMany(p => p.WhishItems)
                .WithOne(wi => wi.Product) // <-- Pass wi.Product here (if WhishItem has a Product property)
                .HasForeignKey(wi => wi.ProductId);

            // 7. Product -> ClothingDetails (One-to-One)
            modelBuilder.Entity<Product>()
                .HasOne(p => p.ClothingDetails)
                .WithOne(cd => cd.Product)
                .HasForeignKey<ClothingDetails>(cd => cd.ProductId);

            // 8. Product -> FragranceDetails (One-to-One)
            modelBuilder.Entity<Product>()
                .HasOne(p => p.FragranceDetails)
                .WithOne(fd => fd.Product)
                .HasForeignKey<FragranceDetails>(fd => fd.ProductId);
 
            // 9. Product -> ProductImage (One-to-Many). Deleting a product deletes its image rows
            // (ProductService also deletes the files on disk)
            modelBuilder.Entity<ProductImage>(entity =>
            {
                entity.HasOne(i => i.Product)
                    .WithMany(p => p.Images)
                    .HasForeignKey(i => i.ProductId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.Property(i => i.FileName).HasMaxLength(100).IsRequired();
                entity.Property(i => i.AltText).HasMaxLength(300);
                entity.HasIndex(i => new { i.ProductId, i.SortOrder });
            });

            // 10. Order -> Adress: optional, and kept when the address is deleted
            // (the order has its own copy of the shipping address)
            modelBuilder.Entity<Order>()
                .HasOne(o => o.Adress)
                .WithMany(a => a.OrderItems)
                .HasForeignKey(o => o.AdressId)
                .OnDelete(DeleteBehavior.SetNull);

            // Uniqueness rules: one cart and one wishlist per user, no duplicate lines
            modelBuilder.Entity<Cart>().HasIndex(c => c.UserId).IsUnique();
            modelBuilder.Entity<WhishList>().HasIndex(w => w.UserId).IsUnique();
            modelBuilder.Entity<CartItem>().HasIndex(ci => new { ci.CartId, ci.ProductVariantId }).IsUnique();
            modelBuilder.Entity<WhishItem>().HasIndex(wi => new { wi.WhishListId, wi.ProductId }).IsUnique();
            modelBuilder.Entity<ProductVariant>().HasIndex(v => v.Sku).IsUnique();

            // Text lengths and money precision
            modelBuilder.Entity<Product>().Property(p => p.Gender).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<ProductVariant>().Property(v => v.Sku).HasMaxLength(64);
            // Optional own price of a variant (null = the product's price)
            modelBuilder.Entity<ProductVariant>().Property(v => v.Price).HasPrecision(18, 2);
            modelBuilder.Entity<OrderItem>().Property(oi => oi.ProductName).HasMaxLength(200).IsRequired();
            modelBuilder.Entity<OrderItem>().Property(oi => oi.VariantLabel).HasMaxLength(100).IsRequired();
            modelBuilder.Entity<Product>().Property(p => p.Price).HasPrecision(18, 2);
            modelBuilder.Entity<Order>().Property(o => o.TotalAmount).HasPrecision(18, 2);
            // Card payments: the return page finds the order by its Stripe session id
            modelBuilder.Entity<Order>().Property(o => o.StripeSessionId).HasMaxLength(255);
            modelBuilder.Entity<Order>().HasIndex(o => o.StripeSessionId);
            modelBuilder.Entity<OrderItem>().Property(oi => oi.UnitPrice).HasPrecision(18, 2);
            modelBuilder.Entity<OrderItem>().Property(oi => oi.SubTotal).HasPrecision(18, 2);

            // Refresh tokens are looked up by their hash on every refresh/logout: unique index
            modelBuilder.Entity<RefreshToken>(entity =>
            {
                entity.HasIndex(t => t.TokenHash).IsUnique();
                entity.Property(t => t.TokenHash).HasMaxLength(128).IsRequired();
                entity.Property(t => t.ReplacedByTokenHash).HasMaxLength(128);

                entity.HasOne(t => t.User)
                    .WithMany(u => u.RefreshTokens)
                    .HasForeignKey(t => t.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Stock holds (5-minute reservations at checkout): one per customer and variant,
            // counted per variant on every checkout and cleaned up by expiry time
            modelBuilder.Entity<StockHold>(entity =>
            {
                entity.HasIndex(h => new { h.ProductVariantId, h.UserId }).IsUnique();
                entity.HasIndex(h => h.ExpiresAt);
                entity.HasOne(h => h.ProductVariant)
                    .WithMany()
                    .HasForeignKey(h => h.ProductVariantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(h => h.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<UserActionToken>(entity =>
            {
                entity.HasKey(t => t.Id);
                entity.HasIndex(t => t.TokenHash).IsUnique();
                entity.Property(t => t.TokenHash).HasMaxLength(128).IsRequired();

                entity.HasOne(t => t.User)
                    .WithMany(u => u.ActionTokens)
                    .HasForeignKey(t => t.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }

        //public DbSet<User> User => Set<User>();
        //public DbSet<Role> Role => Set<Role>();
        //since IdentityDbContext<User, Role, Guid> already exposes Users and Roles
     
        
        public DbSet<Product> Products => Set<Product>();
        public DbSet<Brand> Brands => Set<Brand>();
        public DbSet<Category> Categories => Set<Category>();
        public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
        public DbSet<ProductImage> ProductImages => Set<ProductImage>();
        public DbSet<ClothingDetails> ClothingDetails => Set<ClothingDetails>();
        public DbSet<FragranceDetails> FragranceDetails => Set<FragranceDetails>();
        public DbSet<OrderItem> OrderItems => Set<OrderItem>();
        public DbSet<CartItem> CartItems => Set<CartItem>();
        public DbSet<WhishItem> WhishItems => Set<WhishItem>();
        public DbSet<WhishList> WhishLists => Set<WhishList>();
        public DbSet<Cart> Carts => Set<Cart>();
        public DbSet<Order> Orders => Set<Order>();
        public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
        public DbSet<UserActionToken> UserActionTokens => Set<UserActionToken>();
        public DbSet<StockHold> StockHolds => Set<StockHold>();


    }
}
