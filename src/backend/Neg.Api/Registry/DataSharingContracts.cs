namespace Neg.Api.Registry;

public sealed record CreateDataSharingRequest(
    DataSharingScope Scope,
    Guid? OwnerInstitutionId,
    string DataDomain,
    string Purpose,
    DataClassification Classification,
    int RetentionDays,
    int? AggregationGroupSize,
    string Reason);

public sealed record ReviewDataSharingRequest(string Reason);

public sealed record EvaluateDataSharingRequest(
    DataSharingScope Scope,
    Guid? OwnerInstitutionId,
    string DataDomain,
    string Purpose,
    DataClassification Classification,
    int RetentionDays,
    int? AggregationGroupSize);

public sealed record RevokeDataSharingPolicyRequest(string Reason);

public sealed record DataSharingRequestDto(
    Guid Id,
    Guid RequesterInstitutionId,
    Guid OwnerInstitutionId,
    Guid? RecipientInstitutionId,
    DataSharingScope Scope,
    string DataDomain,
    string Purpose,
    DataClassification RequestedClassification,
    int RequestedRetentionDays,
    int? AggregationGroupSize,
    DataSharingRequestStatus Status,
    Guid? PolicyId,
    DateTimeOffset CreatedAt,
    string Reason);

public sealed record DataSharingPolicyDto(
    Guid Id,
    Guid OwnerInstitutionId,
    Guid? RecipientInstitutionId,
    DataSharingScope Scope,
    string DataDomain,
    string Purpose,
    DataClassification MaximumClassification,
    int RetentionDays,
    int? MinimumAggregationGroupSize,
    DataSharingPolicyStatus Status,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    Guid Version);

public sealed record DataSharingDecisionDto(
    bool Allowed,
    string ReasonCode,
    Guid? PolicyId,
    int? MaximumRetentionDays);

public sealed record DataSharingOperationResult<T>(int StatusCode, T? Data = default, string? ErrorCode = null);
