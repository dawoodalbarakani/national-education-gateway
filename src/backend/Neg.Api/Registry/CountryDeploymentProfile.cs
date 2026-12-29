namespace Neg.Api.Registry;

public sealed class CountryDeploymentProfile
{
    public int Id { get; set; } = 1;
    public string CountryCode { get; set; } = string.Empty;
    public string CountryName { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = string.Empty;
    public RegistryStatus Status { get; set; } = RegistryStatus.Active;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid Version { get; set; } = Guid.NewGuid();
}
