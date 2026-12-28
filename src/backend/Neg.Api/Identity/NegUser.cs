using Microsoft.AspNetCore.Identity;

namespace Neg.Api.Identity;

public sealed class NegUser : IdentityUser<Guid>
{
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
