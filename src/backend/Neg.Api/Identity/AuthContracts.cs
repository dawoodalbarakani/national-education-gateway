namespace Neg.Api.Identity;

public sealed record RegisterRequest(string Username, string Password);

public sealed record LoginRequest(string Username, string Password);

public sealed record EnableTwoFactorRequest(string Code);

public sealed record DisableTwoFactorRequest(string Code);

public sealed record RegenerateRecoveryCodesRequest(string Code);

public sealed record TwoFactorLoginRequest(string? Code, string? RecoveryCode);
