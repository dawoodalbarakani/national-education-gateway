using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

var builder = WebApplication.CreateBuilder(args);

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

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapGet("/", (IOptions<PlatformOptions> options) => Results.Ok(new
{
    name = options.Value.DisplayName,
    status = "running",
    apiVersion = "1.0"
}))
.WithName("GetServiceStatus")
.WithTags("System");

app.MapGet("/api/v1/system/info", (IOptions<PlatformOptions> options) => Results.Ok(new
{
    name = options.Value.DisplayName,
    apiVersion = "1.0"
}))
.WithName("GetSystemInfo")
.WithTags("System")
.WithSummary("Returns public platform and API metadata.");

app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("live")
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.Run();

public partial class Program
{
}
