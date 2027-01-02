using System.Security.Claims;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Neg.Api.Identity;
using Neg.Api.Authorization;
using Neg.Api.Persistence;
using Neg.Api.Registry;
using Neg.Api.Federation;
using Neg.Api.Connectors;
using Neg.Api.Imports;
using Neg.Api.Observability;
using Neg.Api.Deployment;
using Neg.Api.Security;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
builder.AddCountryDeployment();
builder.AddNegObservability();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var trustedProxyAddresses = builder.Configuration.GetSection("Network:TrustedProxyAddresses").Get<string[]>() ?? [];
    foreach (var address in trustedProxyAddresses)
    {
        if (!IPAddress.TryParse(address, out var parsedAddress))
            throw new InvalidOperationException($"Network:TrustedProxyAddresses contains an invalid IP address: {address}");
        options.KnownProxies.Add(parsedAddress);
    }
});

builder.Services
    .AddOptions<PlatformOptions>()
    .BindConfiguration(PlatformOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    };
});

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var databaseConnectionString = builder.Configuration.GetConnectionString("NegDatabase");
if (string.IsNullOrWhiteSpace(databaseConnectionString))
{
    throw new InvalidOperationException(
        "Database connection is required. Configure ConnectionStrings:NegDatabase through a secret store or environment variable.");
}

builder.Services.AddDbContext<NegDbContext>(options =>
    options.UseNpgsql(databaseConnectionString));

builder.Services
    .AddIdentityCore<NegUser>(options =>
    {
        options.User.RequireUniqueEmail = false;
        options.User.AllowedUserNameCharacters =
            "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._";
        options.Password.RequiredLength = 12;
        options.Password.RequiredUniqueChars = 4;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<NegDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.Zero);

var oidcProviders = new OidcProviderRegistry(
    builder.Configuration,
    new EnvironmentSecretReferenceResolver(),
    builder.Configuration.GetValue<bool>($"{CountryDeploymentOptions.SectionName}:Enabled"));
builder.Services.AddSingleton(oidcProviders);

builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

var authentication = builder.Services.AddAuthentication();

foreach (var provider in oidcProviders.Providers)
{
    authentication.AddOpenIdConnect(provider.Scheme, options =>
    {
        options.Authority = provider.Authority;
        options.ClientId = provider.ClientId;
        options.ClientSecret = provider.ClientSecret;
        options.SignInScheme = IdentityConstants.ExternalScheme;
        options.CallbackPath = provider.CallbackPath;
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.UsePkce = true;
        options.RequireHttpsMetadata = true;
        options.SaveTokens = false;
        options.GetClaimsFromUserInfoEndpoint = false;
        options.MapInboundClaims = true;
        options.ProtocolValidator.RequireNonce = true;
        options.CorrelationCookie.HttpOnly = true;
        options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
        options.CorrelationCookie.SameSite = SameSiteMode.None;
        options.NonceCookie.HttpOnly = true;
        options.NonceCookie.SecurePolicy = CookieSecurePolicy.Always;
        options.NonceCookie.SameSite = SameSiteMode.None;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidAudience = provider.ClientId,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Events.OnTokenValidated = context =>
        {
            var subject = context.Principal?.FindFirst("sub")?.Value
                ?? context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrWhiteSpace(subject))
            {
                context.Fail("The identity provider did not return a subject identifier.");
            }

            return Task.CompletedTask;
        };
        options.Events.OnRemoteFailure = context =>
        {
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return context.Response.WriteAsJsonAsync(new { error = "external_authentication_failed" });
        };
    });
}

var countryCookieProfile = builder.Configuration.GetSection(CountryDeploymentOptions.SectionName)
    .Get<CountryDeploymentOptions>() ?? new CountryDeploymentOptions();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = countryCookieProfile.Enabled
        ? $"__Host-NEG.{countryCookieProfile.CountryCode.ToLowerInvariant()}.{countryCookieProfile.DeploymentId}.Auth"
        : "__Host-NEG.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Path = "/";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.Events.OnSigningIn = async context =>
    {
        if (context.Principal is null) return;

        var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<NegUser>>();
        var user = await userManager.GetUserAsync(context.Principal);
        if (user is null) return;

        var privilegedRoles = context.HttpContext.RequestServices
            .GetRequiredService<IConfiguration>()
            .GetSection("Identity:PrivilegedRoles")
            .Get<string[]>()
            ?? ["PlatformAdministrator", "CountryAdministrator", "InstitutionAdministrator"];
        var roles = await userManager.GetRolesAsync(user);
        if (roles.Intersect(privilegedRoles, StringComparer.OrdinalIgnoreCase).Any())
        {
            var minutes = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>()
                .GetValue("Identity:AdministrativeSessionMinutes", 30);
            context.Properties.ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(minutes, 5, 120));
            context.Properties.IsPersistent = false;
        }
    };
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

builder.Services.AddAuthorization();
var loginRateLimit = Math.Clamp(builder.Configuration.GetValue("Security:RateLimits:Login:PermitLimit", 300), 1, 100_000);
var loginRateWindow = Math.Clamp(builder.Configuration.GetValue("Security:RateLimits:Login:WindowSeconds", 300), 1, 86_400);
var twoFactorRateLimit = Math.Clamp(builder.Configuration.GetValue("Security:RateLimits:TwoFactorLogin:PermitLimit", 120), 1, 100_000);
var twoFactorRateWindow = Math.Clamp(builder.Configuration.GetValue("Security:RateLimits:TwoFactorLogin:WindowSeconds", 300), 1, 86_400);
var registrationRateLimit = Math.Clamp(builder.Configuration.GetValue("Security:RateLimits:Registration:PermitLimit", 20), 1, 100_000);
var registrationRateWindow = Math.Clamp(builder.Configuration.GetValue("Security:RateLimits:Registration:WindowSeconds", 3_600), 1, 86_400);
var federationTokenRateLimit = Math.Clamp(builder.Configuration.GetValue("Security:RateLimits:FederationToken:PermitLimit", 10), 1, 100_000);
var federationTokenRateWindow = Math.Clamp(builder.Configuration.GetValue("Security:RateLimits:FederationToken:WindowSeconds", 60), 1, 86_400);
builder.Services.AddSingleton<PartitionedRateLimiter<HttpContext>>(_ =>
    PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        var normalizedPath = httpContext.Request.Path.Value?.TrimEnd('/').ToLowerInvariant();
        var (policy, permitLimit, window) = normalizedPath switch
        {
            "/api/v1/auth/login" => ("auth-login", loginRateLimit, TimeSpan.FromSeconds(loginRateWindow)),
            "/api/v1/auth/login/2fa" => ("auth-2fa", twoFactorRateLimit, TimeSpan.FromSeconds(twoFactorRateWindow)),
            "/api/v1/auth/register" => ("auth-register", registrationRateLimit, TimeSpan.FromSeconds(registrationRateWindow)),
            "/api/v1/federation/token" => ("federation-token", federationTokenRateLimit, TimeSpan.FromSeconds(federationTokenRateWindow)),
            _ => ("default", 100_000, TimeSpan.FromHours(1))
        };
        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"{policy}:{clientIp}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<InstitutionTenantContext>();
builder.Services.AddScoped<IInstitutionTenantContext>(services =>
    services.GetRequiredService<InstitutionTenantContext>());
builder.Services.AddScoped<IInstitutionAuthorizationService, InstitutionAuthorizationService>();
builder.Services.AddScoped<IInstitutionMembershipService, InstitutionMembershipService>();
builder.Services.AddScoped<IInstitutionDataSharingService, InstitutionDataSharingService>();
builder.Services.AddScoped<FederationContext>();
builder.Services.AddScoped<IFederationContext>(services => services.GetRequiredService<FederationContext>());
builder.Services.AddScoped<IPasswordHasher<FederationPartner>, PasswordHasher<FederationPartner>>();
builder.Services.AddScoped<IFederationPartnerService, FederationPartnerService>();
builder.Services.AddScoped<IFederationExchangeService, FederationExchangeService>();
builder.Services.AddScoped<IConnectorService, ConnectorService>();
builder.Services.AddScoped<IImportService, ImportService>();
builder.Services.AddScoped<IAuthorizationHandler, InstitutionPermissionHandler>();

builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])
    .AddDbContextCheck<NegDbContext>("database", tags: ["ready"]);

builder.Services.AddOpenApi("v1", options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "National Education Gateway API";
        document.Info.Version = "1.0";
        document.Info.Description = "The versioned API surface for the National Education Gateway platform.";
        return Task.CompletedTask;
    });
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (builder.Configuration.GetValue<bool>($"{CountryDeploymentOptions.SectionName}:Enabled"))
    app.UseRequestLocalization();
app.UseRouting();
app.UseMiddleware<ClientRateLimitMiddleware>();
app.UseAuthentication();
app.UseMiddleware<RequestSecurityMiddleware>();
app.Use(async (context, next) =>
{
    var privilegedRoles = context.RequestServices.GetRequiredService<IConfiguration>()
        .GetSection("Identity:PrivilegedRoles").Get<string[]>()
        ?? ["PlatformAdministrator", "CountryAdministrator", "InstitutionAdministrator"];
    var isPrivileged = privilegedRoles.Any(context.User.IsInRole);
    var path = context.Request.Path;
    var enrollmentRoute = path.StartsWithSegments("/api/v1/auth/2fa")
        || path.Equals("/api/v1/auth/logout")
        || path.Equals("/api/v1/auth/me");
    if (context.User.Identity?.IsAuthenticated == true && isPrivileged && !enrollmentRoute)
    {
        var users = context.RequestServices.GetRequiredService<UserManager<NegUser>>();
        var user = await users.GetUserAsync(context.User);
        if (user is null || !await users.GetTwoFactorEnabledAsync(user))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "mfa_enrollment_required" });
            return;
        }
    }

    await next();
});
app.UseMiddleware<InstitutionTenantContextMiddleware>();
app.UseMiddleware<FederationAuthenticationMiddleware>();
app.UseAuthorization();

app.MapGet("/", (IOptions<PlatformOptions> options) => Results.Ok(new
{
    name = options.Value.DisplayName,
    status = "running",
    apiVersion = "1.0"
}))
.WithName("GetServiceStatus")
.WithTags("System");

app.MapGet("/api/v1/system/info", (
    IOptions<PlatformOptions> options,
    IOptions<CountryDeploymentOptions> deploymentOptions) =>
{
    var deployment = deploymentOptions.Value;
    return Results.Ok(new
    {
        name = options.Value.DisplayName,
        apiVersion = "1.0",
        countryDeployment = deployment.Enabled ? new
        {
            countryCode = deployment.CountryCode,
            countryName = deployment.CountryName,
            publicOrigin = deployment.PublicOrigin,
            apiOrigin = deployment.ApiOrigin,
            defaultCulture = deployment.DefaultCulture,
            supportedCultures = deployment.SupportedCultures is { Length: > 0 } ? deployment.SupportedCultures : new[] { deployment.DefaultCulture },
            timeZoneId = deployment.TimeZoneId
        } : null
    });
})
.WithName("GetSystemInfo")
.WithTags("System")
.WithSummary("Returns public platform and API metadata.");

app.MapSetupEndpoints();
app.MapAuthenticationEndpoints();
app.MapMultiFactorAuthenticationEndpoints();
app.MapOidcAuthenticationEndpoints();
app.MapInstitutionMembershipEndpoints();
app.MapCountryRegistryEndpoints();
app.MapNationalDashboardEndpoints();
app.MapInstitutionPortalEndpoints();
app.MapMinistryPortalEndpoints();
app.MapMinistryAdministrationEndpoints();
app.MapNationalInstitutionSearchEndpoints();
app.MapNationalInstitutionAuditEndpoints();
app.MapNationalMinistryAuditEndpoints();
app.MapNationalCountryProfileAuditEndpoints();
app.MapNationalAdministrativeUnitAuditEndpoints();
app.MapNationalRegistryAuditExplorerEndpoints();
app.MapNationalRegistryIntegrityEndpoints();
app.MapAdministrativeHierarchyEndpoints();
app.MapEducationalInstitutionEndpoints();
app.MapOrganizationLifecycleEndpoints();
app.MapDataSharingEndpoints();
app.MapFederationPartnerEndpoints();
app.MapFederationEndpoints();
app.MapConnectorEndpoints();
app.MapImportEndpoints();
app.MapReportingEndpoints();

static Task WriteHealthResponse(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json";
    return context.Response.WriteAsJsonAsync(new
    {
        status = report.Status.ToString().ToLowerInvariant(),
        checks = report.Entries
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString().ToLowerInvariant(),
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 2)
            })
    });
}

static HealthCheckOptions CreateHealthCheckOptions(string tag) => new()
{
    Predicate = check => check.Tags.Contains(tag),
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status200OK,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
    },
    ResponseWriter = WriteHealthResponse
};

app.MapHealthChecks("/health", CreateHealthCheckOptions("ready"));
app.MapHealthChecks("/health/live", CreateHealthCheckOptions("live"));
app.MapHealthChecks("/health/ready", CreateHealthCheckOptions("ready"));

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.Run();

public partial class Program
{
}
