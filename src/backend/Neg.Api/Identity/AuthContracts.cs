using System.ComponentModel.DataAnnotations;

namespace Neg.Api.Identity;

public sealed record RegisterRequest(
    [property: StringLength(64, MinimumLength = 3)] string Username,
    [property: StringLength(256)] string Password);

public sealed record LoginRequest(
    [property: StringLength(64, MinimumLength = 3)] string Username,
    [property: StringLength(256)] string Password);

public sealed record EnableTwoFactorRequest([property: StringLength(16, MinimumLength = 6)] string Code);

public sealed record DisableTwoFactorRequest([property: StringLength(16, MinimumLength = 6)] string Code);

public sealed record RegenerateRecoveryCodesRequest([property: StringLength(16, MinimumLength = 6)] string Code);

public sealed record TwoFactorLoginRequest(
    [property: StringLength(16, MinimumLength = 6)] string? Code,
    [property: StringLength(64, MinimumLength = 6)] string? RecoveryCode);
