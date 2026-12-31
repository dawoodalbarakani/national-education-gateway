using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Identity;
using Neg.Api.Federation;
using Neg.Api.Connectors;
using Neg.Api.Imports;
using Neg.Api.Authorization;
using Neg.Api.Registry;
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
            entity.Property<string>("LoginProvider").IsRequired().HasColumnType("text");
            entity.Property<string>("ProviderKey").IsRequired().HasColumnType("text");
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
            entity.Property<string>("LoginProvider").IsRequired().HasColumnType("text");
            entity.Property<string>("Name").IsRequired().HasColumnType("text");
            entity.Property<string>("Value").HasColumnType("text");
            entity.HasKey("UserId", "LoginProvider", "Name");
            entity.ToTable("AspNetUserTokens");
        });

        modelBuilder.Entity<InstitutionMembership>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<int>("ClearanceLevel");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid?>("DepartmentId");
            entity.Property<DateTimeOffset?>("ExpiresAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("InstitutionId");
            entity.Property<InstitutionMembershipStatus>("Status").HasColumnType("integer");
            entity.Property<Guid>("UserId");
            entity.Property<DateTimeOffset>("ValidFrom").HasColumnType("timestamp with time zone");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<DateTimeOffset?>("RevokedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid?>("RevokedByUserId");
            entity.HasKey("Id");
            entity.HasAlternateKey("Id", "InstitutionId");
            entity.HasIndex("InstitutionId", "Status");
            entity.HasIndex("InstitutionId", "CreatedAt");
            entity.HasIndex("UserId", "InstitutionId");
            entity.ToTable("InstitutionMemberships", table =>
            {
                table.HasCheckConstraint("CK_InstitutionMemberships_ClearanceLevel",
                    "\"ClearanceLevel\" >= 0 AND \"ClearanceLevel\" <= 4");
            });
        });

        modelBuilder.Entity<InstitutionMembershipLifecycleEvent>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<Guid>("ActorUserId");
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("EventType").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<Guid>("InstitutionId");
            entity.Property<Guid>("MembershipId");
            entity.Property<DateTimeOffset>("OccurredAt").HasColumnType("timestamp with time zone");
            entity.Property<InstitutionMembershipStatus?>("PreviousStatus").HasColumnType("integer");
            entity.Property<string>("Reason").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("ReasonCode").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<InstitutionMembershipStatus>("NewStatus").HasColumnType("integer");
            entity.HasKey("Id");
            entity.HasIndex("ActorUserId", "OccurredAt");
            entity.HasIndex("InstitutionId", "MembershipId", "OccurredAt");
            entity.HasIndex("MembershipId", "InstitutionId");
            entity.ToTable("InstitutionMembershipLifecycleEvents");
        });

        modelBuilder.Entity<InstitutionRole>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("InstitutionId");
            entity.Property<bool>("IsSystemRole");
            entity.Property<string>("Key").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("Name").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.HasKey("Id");
            entity.HasAlternateKey("Id", "InstitutionId");
            entity.HasIndex("InstitutionId", "Key").IsUnique();
            entity.ToTable("InstitutionRoles");
        });

        modelBuilder.Entity<MembershipRole>(entity =>
        {
            entity.Property<Guid>("InstitutionId");
            entity.Property<Guid>("MembershipId");
            entity.Property<Guid>("RoleId");
            entity.HasKey("MembershipId", "RoleId");
            entity.HasIndex("InstitutionId", "RoleId");
            entity.HasIndex("MembershipId", "InstitutionId");
            entity.HasIndex("RoleId", "InstitutionId");
            entity.ToTable("MembershipRoles");
        });

        modelBuilder.Entity<RolePermission>(entity =>
        {
            entity.Property<Guid>("InstitutionId");
            entity.Property<string>("Permission").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<Guid>("RoleId");
            entity.HasKey("RoleId", "Permission");
            entity.HasIndex("InstitutionId", "Permission");
            entity.HasIndex("RoleId", "InstitutionId");
            entity.ToTable("RolePermissions");
        });

        modelBuilder.Entity<AuthorizationDecisionAudit>(entity =>
        {
            entity.Property<string>("Action").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<bool>("Allowed");
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<DateTimeOffset>("EvaluatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid?>("InstitutionId");
            entity.Property<Guid?>("ResourceId");
            entity.Property<string>("PermissionKey").HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<string>("ReasonCode").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("ResourceType").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<Guid?>("UserId");
            entity.HasKey("Id");
            entity.HasIndex("InstitutionId", "EvaluatedAt");
            entity.HasIndex("UserId", "EvaluatedAt");
            entity.ToTable("AuthorizationDecisionAudits");
        });

        modelBuilder.Entity<CountryDeploymentProfile>(entity =>
        {
            entity.Property<int>("Id").ValueGeneratedNever();
            entity.Property<string>("CountryCode").IsRequired().HasMaxLength(2).HasColumnType("character varying(2)");
            entity.Property<string>("CountryName").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<string>("TimeZoneId").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<RegistryStatus>("Status").HasColumnType("integer");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("CountryCode").IsUnique();
            entity.ToTable("CountryDeploymentProfiles", table =>
            {
                table.HasCheckConstraint("CK_CountryDeploymentProfiles_Singleton", "\"Id\" = 1");
                table.HasCheckConstraint("CK_CountryDeploymentProfiles_CountryCode",
                    "char_length(\"CountryCode\") = 2 AND \"CountryCode\" = upper(\"CountryCode\")");
            });
        });

        modelBuilder.Entity<MinistryAuthority>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("Code").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<string>("Name").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<RegistryStatus>("Status").HasColumnType("integer");
            entity.Property<DateOnly>("ValidFrom").HasColumnType("date");
            entity.Property<DateOnly?>("ValidTo").HasColumnType("date");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.Property<Guid?>("MergedIntoId");
            entity.HasKey("Id");
            entity.HasIndex("Code").IsUnique();
            entity.HasIndex("MergedIntoId");
            entity.HasIndex("Status", "Code");
            entity.ToTable("MinistryAuthorities", table =>
            {
                table.HasCheckConstraint("CK_MinistryAuthorities_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
            });
        });

        modelBuilder.Entity<MinistryMembership>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<Guid>("UserId");
            entity.Property<Guid>("MinistryAuthorityId");
            entity.Property<MinistryPortalRole>("Role").HasColumnType("integer");
            entity.Property<MinistryMembershipStatus>("Status").HasColumnType("integer");
            entity.Property<DateTimeOffset>("ValidFrom").HasColumnType("timestamp with time zone");
            entity.Property<DateTimeOffset?>("ExpiresAt").HasColumnType("timestamp with time zone");
            entity.Property<DateTimeOffset?>("RevokedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("CreatedByUserId");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.HasKey("Id");
            entity.HasIndex("UserId", "MinistryAuthorityId").IsUnique().HasFilter("\"Status\" <> 3");
            entity.HasIndex("MinistryAuthorityId", "Status", "ExpiresAt");
            entity.ToTable("MinistryMemberships", table => table.HasCheckConstraint(
                "CK_MinistryMemberships_Validity", "\"ExpiresAt\" IS NULL OR \"ExpiresAt\" > \"ValidFrom\""));
        });

        modelBuilder.Entity<RegistryAuditEvent>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<Guid>("ActorUserId");
            entity.Property<string>("Action").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<DateTimeOffset>("OccurredAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid?>("PreviousParentId");
            entity.Property<Guid?>("NewParentId");
            entity.Property<string>("Reason").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("ReasonCode").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("RecordId").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("RelatedRecordId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("RecordType").IsRequired().HasMaxLength(48).HasColumnType("character varying(48)");
            entity.Property<RegistryStatus?>("PreviousStatus").HasColumnType("integer");
            entity.Property<RegistryStatus?>("NewStatus").HasColumnType("integer");
            entity.HasKey("Id");
            entity.HasIndex("ActorUserId", "OccurredAt");
            entity.HasIndex("OccurredAt");
            entity.HasIndex("RecordType", "RecordId", "OccurredAt");
            entity.ToTable("RegistryAuditEvents");
        });

        modelBuilder.Entity<AdministrativeUnitType>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("Key").IsRequired().HasMaxLength(48).HasColumnType("character varying(48)");
            entity.Property<int>("LevelOrder");
            entity.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            entity.Property<Guid?>("ParentTypeId");
            entity.HasKey("Id");
            entity.HasIndex("Key").IsUnique();
            entity.HasIndex("ParentTypeId");
            entity.ToTable("AdministrativeUnitTypes", table =>
            {
                table.HasCheckConstraint("CK_AdministrativeUnitTypes_LevelOrder", "\"LevelOrder\" > 0");
            });
        });

        modelBuilder.Entity<AdministrativeUnit>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("Code").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("Name").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<Guid?>("ParentId");
            entity.Property<Guid?>("ParentTypeId");
            entity.Property<RegistryStatus>("Status").HasColumnType("integer");
            entity.Property<Guid>("TypeId");
            entity.Property<DateOnly>("ValidFrom").HasColumnType("date");
            entity.Property<DateOnly?>("ValidTo").HasColumnType("date");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasAlternateKey("Id", "TypeId");
            entity.HasIndex("ParentId", "ParentTypeId");
            entity.HasIndex("ParentId", "Status");
            entity.HasIndex("TypeId", "Code").IsUnique();
            entity.ToTable("AdministrativeUnits", table =>
            {
                table.HasCheckConstraint("CK_AdministrativeUnits_ParentPair",
                    "(\"ParentId\" IS NULL AND \"ParentTypeId\" IS NULL) OR (\"ParentId\" IS NOT NULL AND \"ParentTypeId\" IS NOT NULL)");
                table.HasCheckConstraint("CK_AdministrativeUnits_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
            });
        });

        modelBuilder.Entity<EducationalInstitutionType>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("Key").IsRequired().HasMaxLength(48).HasColumnType("character varying(48)");
            entity.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            entity.HasKey("Id");
            entity.HasIndex("Key").IsUnique();
            entity.ToTable("EducationalInstitutionTypes");
        });

        modelBuilder.Entity<EducationalInstitution>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<Guid?>("AdministrativeUnitId");
            entity.Property<string>("Code").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("DisplayName").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<Guid>("InstitutionTypeId");
            entity.Property<Guid>("MinistryAuthorityId");
            entity.Property<Guid?>("MergedIntoId");
            entity.Property<string>("OfficialName").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            entity.Property<string>("OwnerName").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<InstitutionOwnershipType>("OwnershipType").HasColumnType("integer");
            entity.Property<RegistryStatus>("Status").HasColumnType("integer");
            entity.Property<DateOnly>("ValidFrom").HasColumnType("date");
            entity.Property<DateOnly?>("ValidTo").HasColumnType("date");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("Code").IsUnique();
            entity.HasIndex("MergedIntoId");
            entity.HasIndex("InstitutionTypeId");
            entity.HasIndex("MinistryAuthorityId", "Status");
            entity.HasIndex("AdministrativeUnitId", "Status");
            entity.ToTable("EducationalInstitutions", table =>
            {
                table.HasCheckConstraint("CK_EducationalInstitutions_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
            });
        });

        modelBuilder.Entity<InstitutionDataSharingPolicy>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<DateTimeOffset>("ApprovedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("ApprovedByUserId");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("DataDomain").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<DataClassification>("MaximumClassification").HasColumnType("integer");
            entity.Property<int?>("MinimumAggregationGroupSize");
            entity.Property<Guid>("OwnerInstitutionId");
            entity.Property<string>("Purpose").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid?>("RecipientInstitutionId");
            entity.Property<DateTimeOffset?>("RevokedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid?>("RevokedByUserId");
            entity.Property<string>("RevocationReason").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<int>("RetentionDays");
            entity.Property<DataSharingScope>("Scope").HasColumnType("integer");
            entity.Property<DataSharingPolicyStatus>("Status").HasColumnType("integer");
            entity.Property<DateOnly>("ValidFrom").HasColumnType("date");
            entity.Property<DateOnly?>("ValidTo").HasColumnType("date");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("OwnerInstitutionId", "RecipientInstitutionId", "DataDomain", "Purpose", "Status");
            entity.HasIndex("RecipientInstitutionId");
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

        modelBuilder.Entity<DataSharingRequest>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<int?>("AggregationGroupSize");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("DataDomain").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("DecisionReason").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("Purpose").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid>("OwnerInstitutionId");
            entity.Property<Guid?>("PolicyId");
            entity.Property<Guid?>("RecipientInstitutionId");
            entity.Property<string>("Reason").IsRequired().HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<DataClassification>("RequestedClassification").HasColumnType("integer");
            entity.Property<DateTimeOffset?>("ReviewedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid?>("ReviewedByUserId");
            entity.Property<int>("RequestedRetentionDays");
            entity.Property<Guid>("RequestedByUserId");
            entity.Property<Guid>("RequesterInstitutionId");
            entity.Property<DataSharingRequestStatus>("Status").HasColumnType("integer");
            entity.Property<DataSharingScope>("Scope").HasColumnType("integer");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("OwnerInstitutionId", "Status", "CreatedAt");
            entity.HasIndex("PolicyId");
            entity.HasIndex("RecipientInstitutionId");
            entity.HasIndex("RequesterInstitutionId", "Status", "CreatedAt");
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

        modelBuilder.Entity<DataSharingAuditEvent>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("Action").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<Guid>("ActorUserId");
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<DateTimeOffset>("OccurredAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("OwnerInstitutionId");
            entity.Property<Guid?>("PolicyId");
            entity.Property<string>("Reason").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("ReasonCode").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid?>("RecipientInstitutionId");
            entity.Property<Guid?>("RequestId");
            entity.Property<DataSharingScope>("Scope").HasColumnType("integer");
            entity.HasKey("Id");
            entity.HasIndex("OwnerInstitutionId", "OccurredAt");
            entity.HasIndex("PolicyId");
            entity.HasIndex("RecipientInstitutionId", "OccurredAt");
            entity.HasIndex("RequestId");
            entity.ToTable("DataSharingAuditEvents");
        });

        modelBuilder.Entity<FederationPartner>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("AllowedScopes").IsRequired().HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("ClientId").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("ClientSecretHash").IsRequired().HasMaxLength(512).HasColumnType("character varying(512)");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("DisplayName").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<Guid>("InstitutionId");
            entity.Property<string>("PartnerCode").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<FederationPartnerStatus>("Status").HasColumnType("integer");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("ClientId").IsUnique();
            entity.HasIndex("InstitutionId");
            entity.HasIndex("PartnerCode").IsUnique();
            entity.ToTable("FederationPartners");
        });

        modelBuilder.Entity<FederationAccessToken>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<DateTimeOffset>("ExpiresAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("PartnerId");
            entity.Property<DateTimeOffset?>("RevokedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("Scopes").IsRequired().HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("TokenHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.HasKey("Id");
            entity.HasIndex("PartnerId", "ExpiresAt");
            entity.HasIndex("TokenHash").IsUnique();
            entity.ToTable("FederationAccessTokens");
        });

        modelBuilder.Entity<FederationExchangeRecord>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<int>("Classification");
            entity.Property<string>("ContractVersion").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            entity.Property<string>("CorrelationId").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid>("DestinationInstitutionId");
            entity.Property<string>("DataDomain").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("IdempotencyKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.Property<Guid>("PartnerId");
            entity.Property<Guid>("PolicyId");
            entity.Property<string>("PayloadHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("PayloadJson").IsRequired().HasColumnType("jsonb");
            entity.Property<string>("PayloadSchemaVersion").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            entity.Property<string>("Purpose").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<int>("RetentionDays");
            entity.Property<DateTimeOffset>("ReceivedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("SourceInstitutionId");
            entity.Property<FederationExchangeStatus>("Status").HasColumnType("integer");
            entity.HasKey("Id");
            entity.HasIndex("DestinationInstitutionId", "ReceivedAt");
            entity.HasIndex("PartnerId", "IdempotencyKey").IsUnique();
            entity.HasIndex("PolicyId");
            entity.HasIndex("SourceInstitutionId", "ReceivedAt");
            entity.ToTable("FederationExchangeRecords", table =>
            {
                table.HasCheckConstraint("CK_FederationExchangeRecords_Retention",
                    "\"RetentionDays\" >= 1 AND \"RetentionDays\" <= 3650");
                table.HasCheckConstraint("CK_FederationExchangeRecords_Classification",
                    "\"Classification\" BETWEEN 1 AND 4");
            });
        });

        modelBuilder.Entity<FederationExchangeAuditEvent>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("Action").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid>("DestinationInstitutionId");
            entity.Property<Guid?>("ExchangeId");
            entity.Property<DateTimeOffset>("OccurredAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("PartnerId");
            entity.Property<string>("ReasonCode").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid>("SourceInstitutionId");
            entity.HasKey("Id");
            entity.HasIndex("DestinationInstitutionId", "OccurredAt");
            entity.HasIndex("ExchangeId");
            entity.HasIndex("PartnerId");
            entity.HasIndex("SourceInstitutionId", "OccurredAt");
            entity.ToTable("FederationExchangeAuditEvents");
        });

        modelBuilder.Entity<IntegrationConnector>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("ConfigurationJson").IsRequired().HasColumnType("jsonb");
            entity.Property<string>("ContractVersion").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            entity.Property<string>("CredentialsReference").HasMaxLength(512).HasColumnType("character varying(512)");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("CreatedByUserId");
            entity.Property<string>("DisplayName").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            entity.Property<Guid>("InstitutionId");
            entity.Property<string>("Key").IsRequired().HasMaxLength(48).HasColumnType("character varying(48)");
            entity.Property<string>("Provider").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("ProviderVersion").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<ConnectorStatus>("Status").HasColumnType("integer");
            entity.Property<ConnectorType>("Type").HasColumnType("integer");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("UpdatedByUserId");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("InstitutionId", "Key").IsUnique();
            entity.HasIndex("InstitutionId", "Status");
            entity.ToTable("IntegrationConnectors", table =>
            {
                table.HasCheckConstraint("CK_IntegrationConnectors_Status", "\"Status\" BETWEEN 1 AND 5");
                table.HasCheckConstraint("CK_IntegrationConnectors_Type", "\"Type\" BETWEEN 1 AND 7");
            });
        });

        modelBuilder.Entity<ConnectorHealthEvent>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<DateTimeOffset>("CheckedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("CheckedByUserId");
            entity.Property<Guid>("ConnectorId");
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("Details").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<Guid>("InstitutionId");
            entity.Property<int?>("LatencyMs");
            entity.Property<string>("ReasonCode").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<ConnectorHealthStatus>("Status").HasColumnType("integer");
            entity.HasKey("Id");
            entity.HasIndex("ConnectorId");
            entity.HasIndex("InstitutionId", "ConnectorId", "CheckedAt");
            entity.ToTable("ConnectorHealthEvents", table =>
            {
                table.HasCheckConstraint("CK_ConnectorHealthEvents_Status", "\"Status\" BETWEEN 0 AND 3");
                table.HasCheckConstraint("CK_ConnectorHealthEvents_Latency", "\"LatencyMs\" IS NULL OR (\"LatencyMs\" >= 0 AND \"LatencyMs\" <= 120000)");
            });
        });

        modelBuilder.Entity<ConnectorAuditEvent>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("Action").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            entity.Property<Guid>("ActorUserId");
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid>("ConnectorId");
            entity.Property<Guid>("InstitutionId");
            entity.Property<DateTimeOffset>("OccurredAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("Reason").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<string>("ReasonCode").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.HasKey("Id");
            entity.HasIndex("ConnectorId");
            entity.HasIndex("InstitutionId", "ConnectorId", "OccurredAt");
            entity.ToTable("ConnectorAuditEvents");
        });

        modelBuilder.Entity<ImportBatch>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<int>("Classification");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("CreatedByUserId");
            entity.Property<string>("DataDomain").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid>("InstitutionId");
            entity.Property<string>("IdempotencyKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.Property<int>("ImportedRows");
            entity.Property<int>("DuplicateRows");
            entity.Property<int>("UpdatedRows");
            entity.Property<int>("ConflictRows");
            entity.Property<int>("FailedRows");
            entity.Property<int>("RejectedRows");
            entity.Property<int>("ValidRows");
            entity.Property<int>("TotalRows");
            entity.Property<ImportMode>("Mode").HasColumnType("integer");
            entity.Property<string>("RequestHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("SchemaVersion").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            entity.Property<string>("SourceSystem").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<ImportBatchStatus>("Status").HasColumnType("integer");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("InstitutionId", "CreatedAt");
            entity.HasIndex("InstitutionId", "SourceSystem", "DataDomain", "IdempotencyKey").IsUnique();
            entity.ToTable("ImportBatches", table =>
            {
                table.HasCheckConstraint("CK_ImportBatches_Classification", "\"Classification\" BETWEEN 1 AND 4");
                table.HasCheckConstraint("CK_ImportBatches_Mode", "\"Mode\" BETWEEN 1 AND 2");
                table.HasCheckConstraint("CK_ImportBatches_Status", "\"Status\" BETWEEN 1 AND 6");
                table.HasCheckConstraint("CK_ImportBatches_TotalRows", "\"TotalRows\" BETWEEN 1 AND 5000");
            });
        });

        modelBuilder.Entity<ImportRecord>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<int>("AttemptCount");
            entity.Property<Guid>("BatchId");
            entity.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("InstitutionId");
            entity.Property<string>("LastErrorCode").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<DateTimeOffset?>("ProcessedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("PayloadHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("PayloadJson").IsRequired().HasColumnType("jsonb");
            entity.Property<string>("RecordKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.Property<int>("RowNumber");
            entity.Property<ImportRecordStatus>("Status").HasColumnType("integer");
            entity.Property<string>("ValidationErrorsJson").IsRequired().HasColumnType("jsonb");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("BatchId", "RowNumber").IsUnique();
            entity.HasIndex("BatchId", "Status");
            entity.HasIndex("InstitutionId");
            entity.ToTable("ImportRecords", table =>
            {
                table.HasCheckConstraint("CK_ImportRecords_AttemptCount", "\"AttemptCount\" BETWEEN 0 AND 3");
                table.HasCheckConstraint("CK_ImportRecords_RowNumber", "\"RowNumber\" BETWEEN 1 AND 5000");
                table.HasCheckConstraint("CK_ImportRecords_Status", "\"Status\" BETWEEN 1 AND 8");
            });
        });

        modelBuilder.Entity<ImportedRecord>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<string>("DataDomain").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<int>("Classification");
            entity.Property<Guid>("InstitutionId");
            entity.Property<DateTimeOffset>("ImportedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("LastBatchId");
            entity.Property<string>("PayloadHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("PayloadJson").IsRequired().HasColumnType("jsonb");
            entity.Property<string>("RecordKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            entity.Property<string>("SourceSystem").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasKey("Id");
            entity.HasIndex("InstitutionId", "DataDomain", "RecordKey").IsUnique();
            entity.HasIndex("LastBatchId");
            entity.ToTable("ImportedRecords", table =>
                table.HasCheckConstraint("CK_ImportedRecords_Classification", "\"Classification\" BETWEEN 1 AND 4"));
        });

        modelBuilder.Entity<ImportAttempt>(entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedOnAdd();
            entity.Property<int>("AttemptNumber");
            entity.Property<Guid>("BatchId");
            entity.Property<DateTimeOffset>("CompletedAt").HasColumnType("timestamp with time zone");
            entity.Property<string>("CorrelationId").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<string>("ErrorCode").HasMaxLength(64).HasColumnType("character varying(64)");
            entity.Property<Guid>("InstitutionId");
            entity.Property<Guid>("ActorUserId");
            entity.Property<string>("Message").HasMaxLength(256).HasColumnType("character varying(256)");
            entity.Property<ImportAttemptOutcome>("Outcome").HasColumnType("integer");
            entity.Property<Guid>("RecordId");
            entity.Property<DateTimeOffset>("StartedAt").HasColumnType("timestamp with time zone");
            entity.HasKey("Id");
            entity.HasIndex("BatchId", "StartedAt");
            entity.HasIndex("InstitutionId");
            entity.HasIndex("RecordId", "AttemptNumber").IsUnique();
            entity.ToTable("ImportAttempts", table =>
            {
                table.HasCheckConstraint("CK_ImportAttempts_AttemptNumber", "\"AttemptNumber\" BETWEEN 1 AND 3");
                table.HasCheckConstraint("CK_ImportAttempts_Outcome", "\"Outcome\" BETWEEN 1 AND 5");
            });
        });

        modelBuilder.Entity<MinistryMembership>()
            .HasOne<NegUser>().WithMany()
            .HasForeignKey("UserId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<MinistryMembership>()
            .HasOne<MinistryAuthority>().WithMany()
            .HasForeignKey("MinistryAuthorityId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<MinistryAuthority>()
            .HasOne<MinistryAuthority>().WithMany()
            .HasForeignKey("MergedIntoId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<EducationalInstitution>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("MergedIntoId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<EducationalInstitution>()
            .HasOne<EducationalInstitutionType>().WithMany()
            .HasForeignKey("InstitutionTypeId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<EducationalInstitution>()
            .HasOne<MinistryAuthority>().WithMany()
            .HasForeignKey("MinistryAuthorityId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<EducationalInstitution>()
            .HasOne<AdministrativeUnit>().WithMany()
            .HasForeignKey("AdministrativeUnitId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<AdministrativeUnitType>()
            .HasOne<AdministrativeUnitType>().WithMany()
            .HasForeignKey("ParentTypeId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<AdministrativeUnit>()
            .HasOne<AdministrativeUnitType>().WithMany()
            .HasForeignKey("TypeId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<AdministrativeUnit>()
            .HasOne<AdministrativeUnit>().WithMany()
            .HasForeignKey("ParentId", "ParentTypeId")
            .HasPrincipalKey("Id", "TypeId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<InstitutionMembership>()
            .HasOne<NegUser>().WithMany().HasForeignKey("UserId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<InstitutionMembershipLifecycleEvent>()
            .HasOne<InstitutionMembership>().WithMany()
            .HasForeignKey("MembershipId", "InstitutionId")
            .HasPrincipalKey("Id", "InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<MembershipRole>()
            .HasOne<InstitutionMembership>().WithMany()
            .HasForeignKey("MembershipId", "InstitutionId")
            .HasPrincipalKey("Id", "InstitutionId")
            .OnDelete(DeleteBehavior.Cascade).IsRequired();

        modelBuilder.Entity<MembershipRole>()
            .HasOne<InstitutionRole>().WithMany()
            .HasForeignKey("RoleId", "InstitutionId")
            .HasPrincipalKey("Id", "InstitutionId")
            .OnDelete(DeleteBehavior.Cascade).IsRequired();

        modelBuilder.Entity<RolePermission>()
            .HasOne<InstitutionRole>().WithMany()
            .HasForeignKey("RoleId", "InstitutionId")
            .HasPrincipalKey("Id", "InstitutionId")
            .OnDelete(DeleteBehavior.Cascade).IsRequired();

        modelBuilder.Entity<InstitutionDataSharingPolicy>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("OwnerInstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<InstitutionDataSharingPolicy>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("RecipientInstitutionId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DataSharingRequest>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("RequesterInstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<DataSharingRequest>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("OwnerInstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<DataSharingRequest>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("RecipientInstitutionId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DataSharingRequest>()
            .HasOne<InstitutionDataSharingPolicy>().WithMany()
            .HasForeignKey("PolicyId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DataSharingAuditEvent>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("OwnerInstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<DataSharingAuditEvent>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("RecipientInstitutionId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DataSharingAuditEvent>()
            .HasOne<DataSharingRequest>().WithMany()
            .HasForeignKey("RequestId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DataSharingAuditEvent>()
            .HasOne<InstitutionDataSharingPolicy>().WithMany()
            .HasForeignKey("PolicyId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FederationPartner>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<FederationAccessToken>()
            .HasOne<FederationPartner>().WithMany()
            .HasForeignKey("PartnerId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<FederationExchangeRecord>()
            .HasOne<FederationPartner>().WithMany()
            .HasForeignKey("PartnerId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<FederationExchangeRecord>()
            .HasOne<InstitutionDataSharingPolicy>().WithMany()
            .HasForeignKey("PolicyId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<FederationExchangeRecord>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("SourceInstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<FederationExchangeRecord>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("DestinationInstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<FederationExchangeAuditEvent>()
            .HasOne<FederationExchangeRecord>().WithMany()
            .HasForeignKey("ExchangeId")
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FederationExchangeAuditEvent>()
            .HasOne<FederationPartner>().WithMany()
            .HasForeignKey("PartnerId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<FederationExchangeAuditEvent>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("SourceInstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<FederationExchangeAuditEvent>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("DestinationInstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<IntegrationConnector>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ConnectorHealthEvent>()
            .HasOne<IntegrationConnector>().WithMany()
            .HasForeignKey("ConnectorId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ConnectorHealthEvent>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ConnectorAuditEvent>()
            .HasOne<IntegrationConnector>().WithMany()
            .HasForeignKey("ConnectorId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ConnectorAuditEvent>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ImportBatch>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ImportRecord>()
            .HasOne<ImportBatch>().WithMany()
            .HasForeignKey("BatchId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ImportRecord>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ImportedRecord>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ImportedRecord>()
            .HasOne<ImportBatch>().WithMany()
            .HasForeignKey("LastBatchId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ImportAttempt>()
            .HasOne<ImportBatch>().WithMany()
            .HasForeignKey("BatchId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ImportAttempt>()
            .HasOne<ImportRecord>().WithMany()
            .HasForeignKey("RecordId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

        modelBuilder.Entity<ImportAttempt>()
            .HasOne<EducationalInstitution>().WithMany()
            .HasForeignKey("InstitutionId")
            .OnDelete(DeleteBehavior.Restrict).IsRequired();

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
