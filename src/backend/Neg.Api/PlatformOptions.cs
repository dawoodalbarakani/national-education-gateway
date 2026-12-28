using System.ComponentModel.DataAnnotations;

public sealed class PlatformOptions
{
    public const string SectionName = "Platform";

    [Required]
    [MaxLength(100)]
    public string DisplayName { get; set; } = "National Education Gateway";
}
