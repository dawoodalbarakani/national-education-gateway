FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Neg.Api.csproj", "./"]
RUN dotnet restore "Neg.Api.csproj"

COPY . .
RUN dotnet publish "Neg.Api.csproj" --configuration Release --output /app/publish --no-restore /p:UseAppHost=false

# Build a self-contained EF Core 10 migration bundle for startup-time schema updates.
RUN dotnet tool install --tool-path /tools dotnet-ef --version 10.0.16
RUN ConnectionStrings__NegDatabase="Host=localhost;Port=5432;Database=neg;Username=neg_app;Password=build-only" \
    /tools/dotnet-ef migrations bundle --project Neg.Api.csproj --startup-project Neg.Api.csproj \
    --configuration Release --output /app/efbundle --self-contained --target-runtime linux-x64

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
# Coolify's HTTP health probe uses wget inside the container; Docker HEALTHCHECK uses curl.
RUN apt-get update && apt-get install -y --no-install-recommends curl wget \
    && rm -rf /var/lib/apt/lists/*
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
    CMD curl --fail --silent http://127.0.0.1:8080/health/live || exit 1
COPY --from=build /app/publish .
COPY --from=build /app/efbundle /app/efbundle
COPY docker-entrypoint.sh /app/docker-entrypoint.sh
RUN chmod 755 /app/docker-entrypoint.sh /app/efbundle
ENTRYPOINT ["/app/docker-entrypoint.sh"]
