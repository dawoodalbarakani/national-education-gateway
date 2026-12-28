using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Identity;

namespace Neg.Api.Persistence;

public sealed class NegDbContext(DbContextOptions<NegDbContext> options)
    : IdentityDbContext<NegUser, IdentityRole<Guid>, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<NegUser>(entity =>
        {
            entity.Property(user => user.UserName).HasMaxLength(64).IsRequired();
            entity.Property(user => user.NormalizedUserName).HasMaxLength(64).IsRequired();
            entity.Property(user => user.Email).IsRequired(false);
            entity.Property(user => user.NormalizedEmail).IsRequired(false);
            entity.Property(user => user.CreatedAt).IsRequired();
            entity.HasIndex(user => user.NormalizedUserName).IsUnique();
        });
    }
}
