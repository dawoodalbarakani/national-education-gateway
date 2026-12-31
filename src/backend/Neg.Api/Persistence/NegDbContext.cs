using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Identity;
using Neg.Api.Authorization;
using Neg.Api.Registry;
using Neg.Api.Federation;
using Neg.Api.Connectors;
using Neg.Api.Imports;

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
            .Where(entry => IsTenantScopedEntity(entry.Entity))
            .ToArray();

        if (tenantWrites.Length == 0) return;
        if (tenantContext?.IsResolved != true)
        {
            if (httpContextAccessor?.HttpContext is not null)
                throw new UnauthorizedAccessException("Tenant-scoped persistence writes require a resolved institution tenant context.");
            return;
        }

        var tenantId = tenantContext.InstitutionId!.Value;
        if (tenantWrites.Any(entry => !IsWithinTenant(entry.Entity, tenantId)))
            throw new UnauthorizedAccessException("A persistence write cannot cross the resolved institution tenant boundary.");
    }

    private static bool IsTenantScopedEntity(object entity) => entity is
        InstitutionMembership or InstitutionMembershipLifecycleEvent or InstitutionRole
        or MembershipRole or RolePermission or AuthorizationDecisionAudit
        or InstitutionDataSharingPolicy or DataSharingRequest or DataSharingAuditEvent
        or FederationExchangeRecord or FederationExchangeAuditEvent
        or IntegrationConnector or ConnectorHealthEvent or ConnectorAuditEvent
        or ImportBatch or ImportRecord or ImportedRecord or ImportAttempt;

    private static bool IsWithinTenant(object entity, Guid tenantId) => entity switch
    {
        InstitutionMembership value => value.InstitutionId == tenantId,
        InstitutionMembershipLifecycleEvent value => value.InstitutionId == tenantId,
        InstitutionRole value => value.InstitutionId == tenantId,
        MembershipRole value => value.InstitutionId == tenantId,
        RolePermission value => value.InstitutionId == tenantId,
        AuthorizationDecisionAudit value => value.InstitutionId == tenantId,
        InstitutionDataSharingPolicy value => value.OwnerInstitutionId == tenantId,
        DataSharingRequest value => value.OwnerInstitutionId == tenantId || value.RequesterInstitutionId == tenantId,
        DataSharingAuditEvent value => value.OwnerInstitutionId == tenantId || value.RecipientInstitutionId == tenantId,
        FederationExchangeRecord value => value.DestinationInstitutionId == tenantId,
        FederationExchangeAuditEvent value => value.DestinationInstitutionId == tenantId,
        IntegrationConnector value => value.InstitutionId == tenantId,
        ConnectorHealthEvent value => value.InstitutionId == tenantId,
        ConnectorAuditEvent value => value.InstitutionId == tenantId,
        ImportBatch value => value.InstitutionId == tenantId,
        ImportRecord value => value.InstitutionId == tenantId,
        ImportedRecord value => value.InstitutionId == tenantId,
        ImportAttempt value => value.InstitutionId == tenantId,
        _ => false
    };

    public DbSet<InstitutionMembership> InstitutionMemberships => Set<InstitutionMembership>();
    public DbSet<InstitutionMembershipLifecycleEvent> InstitutionMembershipLifecycleEvents => Set<InstitutionMembershipLifecycleEvent>();
    public DbSet<InstitutionRole> InstitutionRoles => Set<InstitutionRole>();
    public DbSet<MembershipRole> MembershipRoles => Set<MembershipRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AuthorizationDecisionAudit> AuthorizationDecisionAudits => Set<AuthorizationDecisionAudit>();
    public DbSet<CountryDeploymentProfile> CountryDeploymentProfiles => Set<CountryDeploymentProfile>();
    public DbSet<MinistryAuthority> MinistryAuthorities => Set<MinistryAuthority>();
    public DbSet<MinistryMembership> MinistryMemberships => Set<MinistryMembership>();
    public DbSet<RegistryAuditEvent> RegistryAuditEvents => Set<RegistryAuditEvent>();
    public DbSet<AdministrativeUnitType> AdministrativeUnitTypes => Set<AdministrativeUnitType>();
    public DbSet<AdministrativeUnit> AdministrativeUnits => Set<AdministrativeUnit>();
    public DbSet<EducationalInstitutionType> EducationalInstitutionTypes => Set<EducationalInstitutionType>();
    public DbSet<EducationalInstitution> EducationalInstitutions => Set<EducationalInstitution>();
    public DbSet<InstitutionDataSharingPolicy> InstitutionDataSharingPolicies => Set<InstitutionDataSharingPolicy>();
    public DbSet<DataSharingRequest> DataSharingRequests => Set<DataSharingRequest>();
    public DbSet<DataSharingAuditEvent> DataSharingAuditEvents => Set<DataSharingAuditEvent>();
    public DbSet<FederationPartner> FederationPartners => Set<FederationPartner>();
    public DbSet<FederationAccessToken> FederationAccessTokens => Set<FederationAccessToken>();
    public DbSet<FederationExchangeRecord> FederationExchangeRecords => Set<FederationExchangeRecord>();
    public DbSet<FederationExchangeAuditEvent> FederationExchangeAuditEvents => Set<FederationExchangeAuditEvent>();
    public DbSet<IntegrationConnector> IntegrationConnectors => Set<IntegrationConnector>();
    public DbSet<ConnectorHealthEvent> ConnectorHealthEvents => Set<ConnectorHealthEvent>();
    public DbSet<ConnectorAuditEvent> ConnectorAuditEvents => Set<ConnectorAuditEvent>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportRecord> ImportRecords => Set<ImportRecord>();
    public DbSet<ImportedRecord> ImportedRecords => Set<ImportedRecord>();
    public DbSet<ImportAttempt> ImportAttempts => Set<ImportAttempt>();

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
            entity.HasIndex(membership => new { membership.InstitutionId, membership.CreatedAt });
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

        builder.Entity<MinistryMembership>(entity =>
        {
            entity.HasKey(membership => membership.Id);
            entity.Property(membership => membership.Role).IsRequired();
            entity.Property(membership => membership.Status).IsRequired();
            entity.Property(membership => membership.ValidFrom).IsRequired();
            entity.Property(membership => membership.CreatedByUserId).IsRequired();
            entity.Property(membership => membership.CreatedAt).IsRequired();
            entity.Property(membership => membership.UpdatedAt).IsRequired();
            entity.HasOne<NegUser>().WithMany().HasForeignKey(membership => membership.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<MinistryAuthority>().WithMany().HasForeignKey(membership => membership.MinistryAuthorityId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(membership => new { membership.UserId, membership.MinistryAuthorityId })
                .IsUnique().HasFilter("\"Status\" <> 3");
            entity.HasIndex(membership => new { membership.MinistryAuthorityId, membership.Status, membership.ExpiresAt });
            entity.ToTable("MinistryMemberships", table => table.HasCheckConstraint(
                "CK_MinistryMemberships_Validity", "\"ExpiresAt\" IS NULL OR \"ExpiresAt\" > \"ValidFrom\""));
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
            entity.HasIndex(entry => entry.OccurredAt);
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

        builder.Entity<InstitutionDataSharingPolicy>(entity =>
        {
            entity.HasKey(policy => policy.Id);
            entity.Property(policy => policy.DataDomain).HasMaxLength(64).IsRequired();
            entity.Property(policy => policy.Purpose).HasMaxLength(64).IsRequired();
            entity.Property(policy => policy.Scope).IsRequired();
            entity.Property(policy => policy.MaximumClassification).IsRequired();
            entity.Property(policy => policy.RetentionDays).IsRequired();
            entity.Property(policy => policy.Status).IsRequired();
            entity.Property(policy => policy.ValidFrom).IsRequired();
            entity.Property(policy => policy.ApprovedAt).IsRequired();
            entity.Property(policy => policy.CreatedAt).IsRequired();
            entity.Property(policy => policy.RevocationReason).HasMaxLength(256);
            entity.Property(policy => policy.Version).IsConcurrencyToken();
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(policy => policy.OwnerInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(policy => policy.RecipientInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(policy => new
                { policy.OwnerInstitutionId, policy.RecipientInstitutionId, policy.DataDomain, policy.Purpose, policy.Status });
            entity.ToTable("InstitutionDataSharingPolicies", table =>
            {
                table.HasCheckConstraint("CK_InstitutionDataSharingPolicies_Retention",
                    "\"RetentionDays\" >= 1 AND \"RetentionDays\" <= 3650");
                table.HasCheckConstraint("CK_InstitutionDataSharingPolicies_Classification",
                    "\"MaximumClassification\" BETWEEN 1 AND 4");
                table.HasCheckConstraint("CK_InstitutionDataSharingPolicies_Scope",
                    "(\"Scope\" = 1 AND \"RecipientInstitutionId\" IS NOT NULL AND \"OwnerInstitutionId\" <> \"RecipientInstitutionId\") OR (\"Scope\" = 2 AND \"RecipientInstitutionId\" IS NULL AND \"MinimumAggregationGroupSize\" >= 10)");
            });
        });

        builder.Entity<DataSharingRequest>(entity =>
        {
            entity.HasKey(request => request.Id);
            entity.Property(request => request.DataDomain).HasMaxLength(64).IsRequired();
            entity.Property(request => request.Purpose).HasMaxLength(64).IsRequired();
            entity.Property(request => request.Reason).HasMaxLength(256).IsRequired();
            entity.Property(request => request.DecisionReason).HasMaxLength(256);
            entity.Property(request => request.Scope).IsRequired();
            entity.Property(request => request.RequestedClassification).IsRequired();
            entity.Property(request => request.RequestedRetentionDays).IsRequired();
            entity.Property(request => request.Status).IsRequired();
            entity.Property(request => request.CreatedAt).IsRequired();
            entity.Property(request => request.UpdatedAt).IsRequired();
            entity.Property(request => request.Version).IsConcurrencyToken();
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(request => request.RequesterInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(request => request.OwnerInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(request => request.RecipientInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InstitutionDataSharingPolicy>().WithMany()
                .HasForeignKey(request => request.PolicyId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(request => new { request.RequesterInstitutionId, request.Status, request.CreatedAt });
            entity.HasIndex(request => new { request.OwnerInstitutionId, request.Status, request.CreatedAt });
            entity.ToTable("DataSharingRequests", table =>
            {
                table.HasCheckConstraint("CK_DataSharingRequests_Retention",
                    "\"RequestedRetentionDays\" >= 1 AND \"RequestedRetentionDays\" <= 3650");
                table.HasCheckConstraint("CK_DataSharingRequests_Classification",
                    "\"RequestedClassification\" BETWEEN 1 AND 4");
                table.HasCheckConstraint("CK_DataSharingRequests_Scope",
                    "(\"Scope\" = 1 AND \"RecipientInstitutionId\" = \"RequesterInstitutionId\" AND \"OwnerInstitutionId\" <> \"RequesterInstitutionId\" AND \"AggregationGroupSize\" IS NULL) OR (\"Scope\" = 2 AND \"RecipientInstitutionId\" IS NULL AND \"OwnerInstitutionId\" = \"RequesterInstitutionId\" AND \"AggregationGroupSize\" >= 10)");
            });
        });

        builder.Entity<DataSharingAuditEvent>(entity =>
        {
            entity.HasKey(entry => entry.Id);
            entity.Property(entry => entry.Action).HasMaxLength(32).IsRequired();
            entity.Property(entry => entry.ReasonCode).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.Reason).HasMaxLength(256);
            entity.Property(entry => entry.CorrelationId).HasMaxLength(64);
            entity.Property(entry => entry.Scope).IsRequired();
            entity.Property(entry => entry.OccurredAt).IsRequired();
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(entry => entry.OwnerInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(entry => entry.RecipientInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DataSharingRequest>().WithMany()
                .HasForeignKey(entry => entry.RequestId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InstitutionDataSharingPolicy>().WithMany()
                .HasForeignKey(entry => entry.PolicyId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(entry => new { entry.OwnerInstitutionId, entry.OccurredAt });
            entity.HasIndex(entry => new { entry.RecipientInstitutionId, entry.OccurredAt });
            entity.ToTable("DataSharingAuditEvents");
        });

        builder.Entity<FederationPartner>(entity =>
        {
            entity.HasKey(partner => partner.Id);
            entity.Property(partner => partner.PartnerCode).HasMaxLength(32).IsRequired();
            entity.Property(partner => partner.DisplayName).HasMaxLength(160).IsRequired();
            entity.Property(partner => partner.ClientId).HasMaxLength(64).IsRequired();
            entity.Property(partner => partner.ClientSecretHash).HasMaxLength(512).IsRequired();
            entity.Property(partner => partner.AllowedScopes).HasMaxLength(256).IsRequired();
            entity.Property(partner => partner.Status).IsRequired();
            entity.Property(partner => partner.CreatedAt).IsRequired();
            entity.Property(partner => partner.UpdatedAt).IsRequired();
            entity.Property(partner => partner.Version).IsConcurrencyToken();
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(partner => partner.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(partner => partner.PartnerCode).IsUnique();
            entity.HasIndex(partner => partner.ClientId).IsUnique();
            entity.HasIndex(partner => partner.InstitutionId);
            entity.ToTable("FederationPartners");
        });

        builder.Entity<FederationAccessToken>(entity =>
        {
            entity.HasKey(token => token.Id);
            entity.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(token => token.Scopes).HasMaxLength(256).IsRequired();
            entity.Property(token => token.CreatedAt).IsRequired();
            entity.Property(token => token.ExpiresAt).IsRequired();
            entity.HasOne<FederationPartner>().WithMany()
                .HasForeignKey(token => token.PartnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => new { token.PartnerId, token.ExpiresAt });
            entity.ToTable("FederationAccessTokens");
        });

        builder.Entity<FederationExchangeRecord>(entity =>
        {
            entity.HasKey(exchange => exchange.Id);
            entity.Property(exchange => exchange.ContractVersion).HasMaxLength(16).IsRequired();
            entity.Property(exchange => exchange.PayloadSchemaVersion).HasMaxLength(16).IsRequired();
            entity.Property(exchange => exchange.DataDomain).HasMaxLength(64).IsRequired();
            entity.Property(exchange => exchange.Purpose).HasMaxLength(64).IsRequired();
            entity.Property(exchange => exchange.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(exchange => exchange.PayloadHash).HasMaxLength(64).IsRequired();
            entity.Property(exchange => exchange.PayloadJson).HasColumnType("jsonb").IsRequired();
            entity.Property(exchange => exchange.Status).IsRequired();
            entity.Property(exchange => exchange.ReceivedAt).IsRequired();
            entity.Property(exchange => exchange.CorrelationId).HasMaxLength(64).IsRequired();
            entity.HasOne<FederationPartner>().WithMany()
                .HasForeignKey(exchange => exchange.PartnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InstitutionDataSharingPolicy>().WithMany()
                .HasForeignKey(exchange => exchange.PolicyId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(exchange => exchange.SourceInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(exchange => exchange.DestinationInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(exchange => new { exchange.PartnerId, exchange.IdempotencyKey }).IsUnique();
            entity.HasIndex(exchange => new { exchange.SourceInstitutionId, exchange.ReceivedAt });
            entity.HasIndex(exchange => new { exchange.DestinationInstitutionId, exchange.ReceivedAt });
            entity.ToTable("FederationExchangeRecords", table =>
            {
                table.HasCheckConstraint("CK_FederationExchangeRecords_Retention",
                    "\"RetentionDays\" >= 1 AND \"RetentionDays\" <= 3650");
                table.HasCheckConstraint("CK_FederationExchangeRecords_Classification",
                    "\"Classification\" BETWEEN 1 AND 4");
            });
        });

        builder.Entity<FederationExchangeAuditEvent>(entity =>
        {
            entity.HasKey(entry => entry.Id);
            entity.Property(entry => entry.Action).HasMaxLength(32).IsRequired();
            entity.Property(entry => entry.ReasonCode).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.CorrelationId).HasMaxLength(64);
            entity.Property(entry => entry.OccurredAt).IsRequired();
            entity.HasOne<FederationExchangeRecord>().WithMany()
                .HasForeignKey(entry => entry.ExchangeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<FederationPartner>().WithMany()
                .HasForeignKey(entry => entry.PartnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(entry => entry.SourceInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(entry => entry.DestinationInstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(entry => new { entry.SourceInstitutionId, entry.OccurredAt });
            entity.HasIndex(entry => new { entry.DestinationInstitutionId, entry.OccurredAt });
            entity.HasIndex(entry => entry.ExchangeId);
            entity.ToTable("FederationExchangeAuditEvents");
        });

        builder.Entity<IntegrationConnector>(entity =>
        {
            entity.HasKey(connector => connector.Id);
            entity.Property(connector => connector.Key).HasMaxLength(48).IsRequired();
            entity.Property(connector => connector.DisplayName).HasMaxLength(160).IsRequired();
            entity.Property(connector => connector.Type).IsRequired();
            entity.Property(connector => connector.Provider).HasMaxLength(64).IsRequired();
            entity.Property(connector => connector.ContractVersion).HasMaxLength(16).IsRequired();
            entity.Property(connector => connector.ProviderVersion).HasMaxLength(32).IsRequired();
            entity.Property(connector => connector.ConfigurationJson).HasColumnType("jsonb").IsRequired();
            entity.Property(connector => connector.CredentialsReference).HasMaxLength(512);
            entity.Property(connector => connector.Status).IsRequired();
            entity.Property(connector => connector.CreatedAt).IsRequired();
            entity.Property(connector => connector.UpdatedAt).IsRequired();
            entity.Property(connector => connector.Version).IsConcurrencyToken();
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(connector => connector.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(connector => new { connector.InstitutionId, connector.Key }).IsUnique();
            entity.HasIndex(connector => new { connector.InstitutionId, connector.Status });
            entity.ToTable("IntegrationConnectors", table =>
            {
                table.HasCheckConstraint("CK_IntegrationConnectors_Status", "\"Status\" BETWEEN 1 AND 5");
                table.HasCheckConstraint("CK_IntegrationConnectors_Type", "\"Type\" BETWEEN 1 AND 7");
            });
        });

        builder.Entity<ConnectorHealthEvent>(entity =>
        {
            entity.HasKey(health => health.Id);
            entity.Property(health => health.Status).IsRequired();
            entity.Property(health => health.ReasonCode).HasMaxLength(64);
            entity.Property(health => health.Details).HasMaxLength(256);
            entity.Property(health => health.CorrelationId).HasMaxLength(64);
            entity.Property(health => health.CheckedAt).IsRequired();
            entity.HasOne<IntegrationConnector>().WithMany()
                .HasForeignKey(health => health.ConnectorId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(health => health.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(health => new { health.InstitutionId, health.ConnectorId, health.CheckedAt });
            entity.ToTable("ConnectorHealthEvents", table =>
            {
                table.HasCheckConstraint("CK_ConnectorHealthEvents_Status", "\"Status\" BETWEEN 0 AND 3");
                table.HasCheckConstraint("CK_ConnectorHealthEvents_Latency", "\"LatencyMs\" IS NULL OR (\"LatencyMs\" >= 0 AND \"LatencyMs\" <= 120000)");
            });
        });

        builder.Entity<ConnectorAuditEvent>(entity =>
        {
            entity.HasKey(entry => entry.Id);
            entity.Property(entry => entry.Action).HasMaxLength(32).IsRequired();
            entity.Property(entry => entry.ReasonCode).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.Reason).HasMaxLength(256);
            entity.Property(entry => entry.CorrelationId).HasMaxLength(64);
            entity.Property(entry => entry.OccurredAt).IsRequired();
            entity.HasOne<IntegrationConnector>().WithMany()
                .HasForeignKey(entry => entry.ConnectorId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(entry => entry.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(entry => new { entry.InstitutionId, entry.ConnectorId, entry.OccurredAt });
            entity.ToTable("ConnectorAuditEvents");
        });

        builder.Entity<ImportBatch>(entity =>
        {
            entity.HasKey(batch => batch.Id);
            entity.Property(batch => batch.SourceSystem).HasMaxLength(64).IsRequired();
            entity.Property(batch => batch.DataDomain).HasMaxLength(64).IsRequired();
            entity.Property(batch => batch.SchemaVersion).HasMaxLength(16).IsRequired();
            entity.Property(batch => batch.Classification).IsRequired();
            entity.Property(batch => batch.Mode).IsRequired();
            entity.Property(batch => batch.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(batch => batch.RequestHash).HasMaxLength(64).IsRequired();
            entity.Property(batch => batch.Status).IsRequired();
            entity.Property(batch => batch.CorrelationId).HasMaxLength(64);
            entity.Property(batch => batch.CreatedAt).IsRequired();
            entity.Property(batch => batch.UpdatedAt).IsRequired();
            entity.Property(batch => batch.Version).IsConcurrencyToken();
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(batch => batch.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(batch => new
                { batch.InstitutionId, batch.SourceSystem, batch.DataDomain, batch.IdempotencyKey }).IsUnique();
            entity.HasIndex(batch => new { batch.InstitutionId, batch.CreatedAt });
            entity.ToTable("ImportBatches", table =>
            {
                table.HasCheckConstraint("CK_ImportBatches_Classification", "\"Classification\" BETWEEN 1 AND 4");
                table.HasCheckConstraint("CK_ImportBatches_Mode", "\"Mode\" BETWEEN 1 AND 2");
                table.HasCheckConstraint("CK_ImportBatches_Status", "\"Status\" BETWEEN 1 AND 6");
                table.HasCheckConstraint("CK_ImportBatches_TotalRows", "\"TotalRows\" BETWEEN 1 AND 5000");
            });
        });

        builder.Entity<ImportRecord>(entity =>
        {
            entity.HasKey(record => record.Id);
            entity.Property(record => record.RecordKey).HasMaxLength(128).IsRequired();
            entity.Property(record => record.PayloadHash).HasMaxLength(64).IsRequired();
            entity.Property(record => record.PayloadJson).HasColumnType("jsonb").IsRequired();
            entity.Property(record => record.ValidationErrorsJson).HasColumnType("jsonb").IsRequired();
            entity.Property(record => record.Status).IsRequired();
            entity.Property(record => record.LastErrorCode).HasMaxLength(64);
            entity.Property(record => record.CreatedAt).IsRequired();
            entity.Property(record => record.UpdatedAt).IsRequired();
            entity.Property(record => record.Version).IsConcurrencyToken();
            entity.HasOne<ImportBatch>().WithMany()
                .HasForeignKey(record => record.BatchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(record => record.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(record => new { record.BatchId, record.RowNumber }).IsUnique();
            entity.HasIndex(record => new { record.BatchId, record.Status });
            entity.ToTable("ImportRecords", table =>
            {
                table.HasCheckConstraint("CK_ImportRecords_AttemptCount", "\"AttemptCount\" BETWEEN 0 AND 3");
                table.HasCheckConstraint("CK_ImportRecords_RowNumber", "\"RowNumber\" BETWEEN 1 AND 5000");
                table.HasCheckConstraint("CK_ImportRecords_Status", "\"Status\" BETWEEN 1 AND 8");
            });
        });

        builder.Entity<ImportedRecord>(entity =>
        {
            entity.HasKey(record => record.Id);
            entity.Property(record => record.DataDomain).HasMaxLength(64).IsRequired();
            entity.Property(record => record.Classification).IsRequired();
            entity.Property(record => record.RecordKey).HasMaxLength(128).IsRequired();
            entity.Property(record => record.PayloadHash).HasMaxLength(64).IsRequired();
            entity.Property(record => record.PayloadJson).HasColumnType("jsonb").IsRequired();
            entity.Property(record => record.SourceSystem).HasMaxLength(64).IsRequired();
            entity.Property(record => record.ImportedAt).IsRequired();
            entity.Property(record => record.UpdatedAt).IsRequired();
            entity.Property(record => record.Version).IsConcurrencyToken();
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(record => record.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ImportBatch>().WithMany()
                .HasForeignKey(record => record.LastBatchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(record => new { record.InstitutionId, record.DataDomain, record.RecordKey }).IsUnique();
            entity.ToTable("ImportedRecords", table =>
                table.HasCheckConstraint("CK_ImportedRecords_Classification", "\"Classification\" BETWEEN 1 AND 4"));
        });

        builder.Entity<ImportAttempt>(entity =>
        {
            entity.HasKey(attempt => attempt.Id);
            entity.Property(attempt => attempt.ActorUserId).IsRequired();
            entity.Property(attempt => attempt.Outcome).IsRequired();
            entity.Property(attempt => attempt.ErrorCode).HasMaxLength(64);
            entity.Property(attempt => attempt.Message).HasMaxLength(256);
            entity.Property(attempt => attempt.CorrelationId).HasMaxLength(64);
            entity.Property(attempt => attempt.StartedAt).IsRequired();
            entity.Property(attempt => attempt.CompletedAt).IsRequired();
            entity.HasOne<ImportBatch>().WithMany()
                .HasForeignKey(attempt => attempt.BatchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ImportRecord>().WithMany()
                .HasForeignKey(attempt => attempt.RecordId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EducationalInstitution>().WithMany()
                .HasForeignKey(attempt => attempt.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(attempt => new { attempt.RecordId, attempt.AttemptNumber }).IsUnique();
            entity.HasIndex(attempt => new { attempt.BatchId, attempt.StartedAt });
            entity.ToTable("ImportAttempts", table =>
            {
                table.HasCheckConstraint("CK_ImportAttempts_AttemptNumber", "\"AttemptNumber\" BETWEEN 1 AND 3");
                table.HasCheckConstraint("CK_ImportAttempts_Outcome", "\"Outcome\" BETWEEN 1 AND 5");
            });
        });
    }
}
