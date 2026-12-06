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

            // 4. Product -> OrderItem (One-to-Many)
            modelBuilder.Entity<Product>()
                .HasMany(p => p.OrderItems)
                .WithOne(oi => oi.Product)
                .HasForeignKey(oi => oi.ProductId)
                .OnDelete(DeleteBehavior.Restrict);

            // 5. Product -> CartItem (One-to-Many)
            modelBuilder.Entity<Product>()
                .HasMany(p => p.CartItems)
                .WithOne(ci => ci.Product) // <-- Pass ci.Product here
                .HasForeignKey(ci => ci.ProductId);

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


    }
}
