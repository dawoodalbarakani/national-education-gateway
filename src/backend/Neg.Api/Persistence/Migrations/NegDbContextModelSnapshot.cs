using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
public sealed class NegDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "10.0.16")
            .HasAnnotation("Relational:MaxIdentifierLength", 63)
            .HasAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

        modelBuilder.Entity<NegUser>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<int>("AccessFailedCount");
            entity.Property<string>("ConcurrencyStamp").IsConcurrencyToken().HasColumnType("text");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("Email").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<bool>("EmailConfirmed");
            entity.Property<bool>("LockoutEnabled");
            entity.Property<DateTimeOffset?>("LockoutEnd").HasColumnType("timestamp with time zone");
            entity.Property<string>("NormalizedEmail").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("NormalizedUserName").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("PasswordHash").HasColumnType("text");
            entity.Property<string>("PhoneNumber").HasColumnType("text");
            entity.Property<bool>("PhoneNumberConfirmed");
            entity.Property<string>("SecurityStamp").HasColumnType("text");
            entity.Property<bool>("TwoFactorEnabled");
            entity.Property<string>("UserName").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.HasKey("Id");
            entity.HasIndex("NormalizedEmail").HasDatabaseName("EmailIndex");
            entity.HasIndex("NormalizedUserName").IsUnique().HasDatabaseName("UserNameIndex");
            entity.ToTable("AspNetUsers");
        });

        modelBuilder.Entity<IdentityRole<Guid>>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("ConcurrencyStamp").IsConcurrencyToken().HasColumnType("text");
            entity.Property<string>("Name").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("NormalizedName").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.HasKey("Id");
            entity.HasIndex("NormalizedName").IsUnique().HasDatabaseName("RoleNameIndex");
            entity.ToTable("AspNetRoles");
        });

        modelBuilder.Entity<IdentityRoleClaim<Guid>>(entity =>
        {
            entity.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("integer")
                .HasAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);
            entity.Property<string>("ClaimType").HasColumnType("text");
            entity.Property<string>("ClaimValue").HasColumnType("text");
            entity.Property<Guid>("RoleId");
            entity.HasKey("Id");
            entity.HasIndex("RoleId");
            entity.ToTable("AspNetRoleClaims");
        });

        modelBuilder.Entity<IdentityUserClaim<Guid>>(entity =>
        {
            entity.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("integer")
                .HasAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);
            entity.Property<string>("ClaimType").HasColumnType("text");
            entity.Property<string>("ClaimValue").HasColumnType("text");
            entity.Property<Guid>("UserId");
            entity.HasKey("Id");
            entity.HasIndex("UserId");
            entity.ToTable("AspNetUserClaims");
        });

        modelBuilder.Entity<IdentityUserLogin<Guid>>(entity =>
        {
            entity.Property<string>("LoginProvider").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.Property<string>("ProviderKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.Property<string>("ProviderDisplayName").HasColumnType("text");
            entity.Property<Guid>("UserId");
            entity.HasKey("LoginProvider", "ProviderKey");
            entity.HasIndex("UserId");
            entity.ToTable("AspNetUserLogins");
        });

        modelBuilder.Entity<IdentityUserRole<Guid>>(entity =>
        {
            entity.Property<Guid>("UserId");
            entity.Property<Guid>("RoleId");
            entity.HasKey("UserId", "RoleId");
            entity.HasIndex("RoleId");
            entity.ToTable("AspNetUserRoles");
        });

        modelBuilder.Entity<IdentityUserToken<Guid>>(entity =>
        {
            entity.Property<Guid>("UserId");
            entity.Property<string>("LoginProvider").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.Property<string>("Name").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.Property<string>("Value").HasColumnType("text");
            entity.HasKey("UserId", "LoginProvider", "Name");
            entity.ToTable("AspNetUserTokens");
        });

        modelBuilder.Entity<IdentityRoleClaim<Guid>>()
            .HasOne<IdentityRole<Guid>>().WithMany().HasForeignKey("RoleId").OnDelete(DeleteBehavior.Cascade).IsRequired();

        modelBuilder.Entity<IdentityUserClaim<Guid>>()
            .HasOne<NegUser>().WithMany().HasForeignKey("UserId").OnDelete(DeleteBehavior.Cascade).IsRequired();

        modelBuilder.Entity<IdentityUserLogin<Guid>>()
            .HasOne<NegUser>().WithMany().HasForeignKey("UserId").OnDelete(DeleteBehavior.Cascade).IsRequired();

        modelBuilder.Entity<IdentityUserRole<Guid>>()
            .HasOne<NegUser>().WithMany().HasForeignKey("UserId").OnDelete(DeleteBehavior.Cascade).IsRequired();

        modelBuilder.Entity<IdentityUserRole<Guid>>()
            .HasOne<IdentityRole<Guid>>().WithMany().HasForeignKey("RoleId").OnDelete(DeleteBehavior.Cascade).IsRequired();

        modelBuilder.Entity<IdentityUserToken<Guid>>()
            .HasOne<NegUser>().WithMany().HasForeignKey("UserId").OnDelete(DeleteBehavior.Cascade).IsRequired();
    }
}
