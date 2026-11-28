using HabitLoop.UserService.Domain;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.UserService.Data;

/// <summary>EF Core context for <c>users_db</c> (schema frozen in docs/contracts/database.md).</summary>
public sealed class UsersDbContext(DbContextOptions<UsersDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.ToTable("users");
            user.HasKey(u => u.Id);
            user.Property(u => u.Email).HasMaxLength(254).IsRequired();
            user.HasIndex(u => u.Email).IsUnique();
            user.Property(u => u.PasswordHash).HasMaxLength(100).IsRequired();
            user.Property(u => u.DisplayName).HasMaxLength(80).IsRequired();
            user.Property(u => u.Timezone).HasMaxLength(64).IsRequired();

            user.PrimitiveCollection(u => u.Interests)
                .IsRequired()
                .ElementType(e => e.HasConversion<string>());
        });
    }
}
