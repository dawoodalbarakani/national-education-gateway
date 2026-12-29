using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Identity;
using Neg.Api.Authorization;
using Neg.Api.Registry;

namespace Neg.Api.Persistence;

public sealed class NegDbContext(
    DbContextOptions<NegDbContext> options,
    IInstitutionTenantContext? tenantContext = null,
    IHttpContextAccessor? httpContextAccessor = null)
    : IdentityDbContext<NegUser, IdentityRole<Guid>, Guid>(options)
{
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceTenantWriteBoundary();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnforceTenantWriteBoundary();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnforceTenantWriteBoundary()
    {
        var tenantWrites = ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => (Entry: entry, TenantId: GetEntityTenantId(entry.Entity)))
            .Where(item => item.TenantId.HasValue)
            .ToArray();

        if (tenantWrites.Length == 0) return;
        if (tenantContext?.IsResolved != true)
        {
            if (httpContextAccessor?.HttpContext is not null)
                throw new UnauthorizedAccessException("Tenant-scoped persistence writes require a resolved institution tenant context.");
            return;
        }

        var tenantId = tenantContext.InstitutionId;
        foreach (var item in tenantWrites)
        {
            if (item.TenantId != tenantId)
                throw new UnauthorizedAccessException("A persistence write cannot cross the resolved institution tenant boundary.");
        }
    }

    private static Guid? GetEntityTenantId(object entity) => entity switch
    {
        InstitutionMembership value => value.InstitutionId,
        InstitutionMembershipLifecycleEvent value => value.InstitutionId,
        InstitutionRole value => value.InstitutionId,
        MembershipRole value => value.InstitutionId,
        RolePermission value => value.InstitutionId,
        AuthorizationDecisionAudit value => value.InstitutionId,
        _ => null
    };

    public DbSet<InstitutionMembership> InstitutionMemberships => Set<InstitutionMembership>();
    public DbSet<InstitutionMembershipLifecycleEvent> InstitutionMembershipLifecycleEvents => Set<InstitutionMembershipLifecycleEvent>();
    public DbSet<InstitutionRole> InstitutionRoles => Set<InstitutionRole>();
    public DbSet<MembershipRole> MembershipRoles => Set<MembershipRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AuthorizationDecisionAudit> AuthorizationDecisionAudits => Set<AuthorizationDecisionAudit>();
    public DbSet<CountryDeploymentProfile> CountryDeploymentProfiles => Set<CountryDeploymentProfile>();
    public DbSet<MinistryAuthority> MinistryAuthorities => Set<MinistryAuthority>();
    public DbSet<RegistryAuditEvent> RegistryAuditEvents => Set<RegistryAuditEvent>();
    public DbSet<AdministrativeUnitType> AdministrativeUnitTypes => Set<AdministrativeUnitType>();
    public DbSet<AdministrativeUnit> AdministrativeUnits => Set<AdministrativeUnit>();
    public DbSet<EducationalInstitutionType> EducationalInstitutionTypes => Set<EducationalInstitutionType>();
    public DbSet<EducationalInstitution> EducationalInstitutions => Set<EducationalInstitution>();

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

        builder.Entity<InstitutionMembership>(entity =>
        {
            entity.HasKey(membership => membership.Id);
            entity.HasAlternateKey(membership => new { membership.Id, membership.InstitutionId });
            entity.Property(membership => membership.Status).IsRequired();
            entity.Property(membership => membership.ClearanceLevel).IsRequired();
            entity.Property(membership => membership.ValidFrom).IsRequired();
            entity.Property(membership => membership.CreatedAt).IsRequired();
            entity.Property(membership => membership.UpdatedAt).IsRequired();
            entity.Property(membership => membership.RevokedAt);
            entity.Property(membership => membership.RevokedByUserId);
            entity.HasIndex(membership => new { membership.UserId, membership.InstitutionId });
            entity.HasIndex(membership => new { membership.InstitutionId, membership.Status });
            entity.HasOne<NegUser>()
                .WithMany()
                .HasForeignKey(membership => membership.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable("InstitutionMemberships", table =>
                table.HasCheckConstraint(
                    "CK_InstitutionMemberships_ClearanceLevel",
                    "\"ClearanceLevel\" >= 0 AND \"ClearanceLevel\" <= 4"));
        });

        builder.Entity<InstitutionMembershipLifecycleEvent>(entity =>
        {
            entity.HasKey(entry => entry.Id);
            entity.Property(entry => entry.EventType).HasMaxLength(32).IsRequired();
            entity.Property(entry => entry.ReasonCode).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.Reason).HasMaxLength(256);
            entity.Property(entry => entry.CorrelationId).HasMaxLength(64);
            entity.Property(entry => entry.OccurredAt).IsRequired();
            entity.HasOne<InstitutionMembership>()
                .WithMany()
                .HasForeignKey(entry => new { entry.MembershipId, entry.InstitutionId })
                .HasPrincipalKey(membership => new { membership.Id, membership.InstitutionId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(entry => new { entry.MembershipId, entry.InstitutionId });
            entity.HasIndex(entry => new { entry.InstitutionId, entry.MembershipId, entry.OccurredAt });
            entity.HasIndex(entry => new { entry.ActorUserId, entry.OccurredAt });
            entity.ToTable("InstitutionMembershipLifecycleEvents");
        });

        builder.Entity<InstitutionRole>(entity =>
        {
            entity.HasKey(role => role.Id);
            entity.HasAlternateKey(role => new { role.Id, role.InstitutionId });
            entity.Property(role => role.Key).HasMaxLength(64).IsRequired();
            entity.Property(role => role.Name).HasMaxLength(128).IsRequired();
            entity.Property(role => role.CreatedAt).IsRequired();
            entity.HasIndex(role => new { role.InstitutionId, role.Key }).IsUnique();
            entity.ToTable("InstitutionRoles");
        });

        builder.Entity<MembershipRole>(entity =>
        {
            entity.HasKey(assignment => new { assignment.MembershipId, assignment.RoleId });
            entity.HasOne<InstitutionMembership>()
                .WithMany()
                .HasForeignKey(assignment => new { assignment.MembershipId, assignment.InstitutionId })
                .HasPrincipalKey(membership => new { membership.Id, membership.InstitutionId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<InstitutionRole>()
                .WithMany()
                .HasForeignKey(assignment => new { assignment.RoleId, assignment.InstitutionId })
                .HasPrincipalKey(role => new { role.Id, role.InstitutionId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(assignment => new { assignment.MembershipId, assignment.InstitutionId });
            entity.HasIndex(assignment => new { assignment.RoleId, assignment.InstitutionId });
            entity.HasIndex(assignment => new { assignment.InstitutionId, assignment.RoleId });
            entity.ToTable("MembershipRoles");
        });

        builder.Entity<RolePermission>(entity =>
        {
            entity.HasKey(grant => new { grant.RoleId, grant.Permission });
            entity.Property(grant => grant.Permission).HasMaxLength(160).IsRequired();
            entity.HasOne<InstitutionRole>()
                .WithMany()
                .HasForeignKey(grant => new { grant.RoleId, grant.InstitutionId })
                .HasPrincipalKey(role => new { role.Id, role.InstitutionId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(grant => new { grant.RoleId, grant.InstitutionId });
            entity.HasIndex(grant => new { grant.InstitutionId, grant.Permission });
            entity.ToTable("RolePermissions");
        });

        builder.Entity<AuthorizationDecisionAudit>(entity =>
        {
            entity.HasKey(audit => audit.Id);
            entity.Property(audit => audit.ResourceType).HasMaxLength(64).IsRequired();
            entity.Property(audit => audit.Action).HasMaxLength(64).IsRequired();
            entity.Property(audit => audit.PermissionKey).HasMaxLength(160);
            entity.Property(audit => audit.ReasonCode).HasMaxLength(64).IsRequired();
            entity.Property(audit => audit.CorrelationId).HasMaxLength(64);
            entity.Property(audit => audit.EvaluatedAt).IsRequired();
            entity.HasIndex(audit => new { audit.InstitutionId, audit.EvaluatedAt });
            entity.HasIndex(audit => new { audit.UserId, audit.EvaluatedAt });
            entity.ToTable("AuthorizationDecisionAudits");
        });

        builder.Entity<CountryDeploymentProfile>(entity =>
        {
            entity.HasKey(profile => profile.Id);
            entity.Property(profile => profile.Id).ValueGeneratedNever();
            entity.Property(profile => profile.CountryCode).HasMaxLength(2).IsRequired();
            entity.Property(profile => profile.CountryName).HasMaxLength(160).IsRequired();
            entity.Property(profile => profile.TimeZoneId).HasMaxLength(64).IsRequired();
            entity.Property(profile => profile.Status).IsRequired();
            entity.Property(profile => profile.CreatedAt).IsRequired();
            entity.Property(profile => profile.UpdatedAt).IsRequired();
            entity.Property(profile => profile.Version).IsConcurrencyToken();
            entity.HasIndex(profile => profile.CountryCode).IsUnique();
            entity.ToTable("CountryDeploymentProfiles", table =>
            {
                table.HasCheckConstraint("CK_CountryDeploymentProfiles_Singleton", "\"Id\" = 1");
                table.HasCheckConstraint("CK_CountryDeploymentProfiles_CountryCode",
                    "char_length(\"CountryCode\") = 2 AND \"CountryCode\" = upper(\"CountryCode\")");
            });
        });

        builder.Entity<MinistryAuthority>(entity =>
        {
            entity.HasKey(ministry => ministry.Id);
            entity.Property(ministry => ministry.Code).HasMaxLength(32).IsRequired();
            entity.Property(ministry => ministry.Name).HasMaxLength(160).IsRequired();
            entity.Property(ministry => ministry.Status).IsRequired();
            entity.Property(ministry => ministry.ValidFrom).IsRequired();
            entity.Property(ministry => ministry.CreatedAt).IsRequired();
            entity.Property(ministry => ministry.UpdatedAt).IsRequired();
            entity.Property(ministry => ministry.Version).IsConcurrencyToken();
            entity.Property(ministry => ministry.MergedIntoId);
            entity.HasOne<MinistryAuthority>().WithMany()
                .HasForeignKey(ministry => ministry.MergedIntoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(ministry => ministry.MergedIntoId);
            entity.HasIndex(ministry => ministry.Code).IsUnique();
            entity.HasIndex(ministry => new { ministry.Status, ministry.Code });
            entity.ToTable("MinistryAuthorities", table =>
                table.HasCheckConstraint("CK_MinistryAuthorities_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\""));
        });

        builder.Entity<RegistryAuditEvent>(entity =>
        {
            entity.HasKey(entry => entry.Id);
            entity.Property(entry => entry.RecordType).HasMaxLength(48).IsRequired();
            entity.Property(entry => entry.RecordId).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.RelatedRecordId).HasMaxLength(64);
            entity.Property(entry => entry.Action).HasMaxLength(32).IsRequired();
            entity.Property(entry => entry.ReasonCode).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.Reason).HasMaxLength(256);
            entity.Property(entry => entry.CorrelationId).HasMaxLength(64);
            entity.Property(entry => entry.OccurredAt).IsRequired();
            entity.Property(entry => entry.PreviousParentId);
            entity.Property(entry => entry.NewParentId);
            entity.HasIndex(entry => new { entry.RecordType, entry.RecordId, entry.OccurredAt });
            entity.HasIndex(entry => new { entry.ActorUserId, entry.OccurredAt });
            entity.ToTable("RegistryAuditEvents");
        });

        builder.Entity<AdministrativeUnitType>(entity =>
        {
            entity.HasKey(type => type.Id);
            entity.Property(type => type.Key).HasMaxLength(48).IsRequired();
            entity.Property(type => type.Name).HasMaxLength(120).IsRequired();
            entity.Property(type => type.LevelOrder).IsRequired();
            entity.Property(type => type.CreatedAt).IsRequired();
            entity.HasIndex(type => type.Key).IsUnique();
            entity.HasOne<AdministrativeUnitType>()
                .WithMany()
                .HasForeignKey(type => type.ParentTypeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable("AdministrativeUnitTypes", table =>
                table.HasCheckConstraint("CK_AdministrativeUnitTypes_LevelOrder", "\"LevelOrder\" > 0"));
        });

        builder.Entity<AdministrativeUnit>(entity =>
        {
            entity.HasKey(unit => unit.Id);
            entity.HasAlternateKey(unit => new { unit.Id, unit.TypeId });
            entity.Property(unit => unit.Code).HasMaxLength(32).IsRequired();
            entity.Property(unit => unit.Name).HasMaxLength(160).IsRequired();
            entity.Property(unit => unit.Status).IsRequired();
            entity.Property(unit => unit.ValidFrom).IsRequired();
            entity.Property(unit => unit.CreatedAt).IsRequired();
            entity.Property(unit => unit.UpdatedAt).IsRequired();
            entity.Property(unit => unit.Version).IsConcurrencyToken();
            entity.HasOne<AdministrativeUnitType>()
                .WithMany()
                .HasForeignKey(unit => unit.TypeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AdministrativeUnit>()
                .WithMany()
                .HasForeignKey(unit => new { unit.ParentId, unit.ParentTypeId })
                .HasPrincipalKey(parent => new { parent.Id, parent.TypeId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(unit => new { unit.TypeId, unit.Code }).IsUnique();
            entity.HasIndex(unit => new { unit.ParentId, unit.Status });
            entity.ToTable("AdministrativeUnits", table =>
            {
                table.HasCheckConstraint("CK_AdministrativeUnits_ParentPair",
                    "(\"ParentId\" IS NULL AND \"ParentTypeId\" IS NULL) OR (\"ParentId\" IS NOT NULL AND \"ParentTypeId\" IS NOT NULL)");
                table.HasCheckConstraint("CK_AdministrativeUnits_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
            });
        });

        builder.Entity<EducationalInstitutionType>(entity =>
        {
            entity.HasKey(type => type.Id);
            entity.Property(type => type.Key).HasMaxLength(48).IsRequired();
            entity.Property(type => type.Name).HasMaxLength(120).IsRequired();
            entity.Property(type => type.CreatedAt).IsRequired();
            entity.HasIndex(type => type.Key).IsUnique();
            entity.ToTable("EducationalInstitutionTypes");
        });

        builder.Entity<EducationalInstitution>(entity =>
        {
            entity.HasKey(institution => institution.Id);
            entity.Property(institution => institution.Code).HasMaxLength(32).IsRequired();
            entity.Property(institution => institution.OfficialName).HasMaxLength(200).IsRequired();
            entity.Property(institution => institution.DisplayName).HasMaxLength(160).IsRequired();
            entity.Property(institution => institution.OwnershipType).IsRequired();
            entity.Property(institution => institution.OwnerName).HasMaxLength(160).IsRequired();
            entity.Property(institution => institution.Status).IsRequired();
            entity.Property(institution => institution.ValidFrom).IsRequired();
            entity.Property(institution => institution.CreatedAt).IsRequired();
            entity.Property(institution => institution.UpdatedAt).IsRequired();
            entity.Property(institution => institution.Version).IsConcurrencyToken();
            entity.Property(institution => institution.MergedIntoId);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(institution => institution.MergedIntoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitutionType>()
                .WithMany()
                .HasForeignKey(institution => institution.InstitutionTypeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<MinistryAuthority>()
                .WithMany()
                .HasForeignKey(institution => institution.MinistryAuthorityId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AdministrativeUnit>()
                .WithMany()
                .HasForeignKey(institution => institution.AdministrativeUnitId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(institution => institution.Code).IsUnique();
            entity.HasIndex(institution => institution.MergedIntoId);
            entity.HasIndex(institution => new { institution.MinistryAuthorityId, institution.Status });
            entity.HasIndex(institution => new { institution.AdministrativeUnitId, institution.Status });
            entity.ToTable("EducationalInstitutions", table =>
                table.HasCheckConstraint("CK_EducationalInstitutions_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\""));
        });
    }
}
