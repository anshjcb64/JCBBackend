# AshPro API image. Build context: this folder (backend/).
#   docker build -t ashpro-api backend
# Secrets (ConnectionStrings__Supabase, Jwt__Key, Smtp__*) are runtime environment variables, never build args.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Restore first so the package layer is cached until the project file changes.
COPY AshPro.Api/AshPro.Api.csproj AshPro.Api/
RUN dotnet restore AshPro.Api/AshPro.Api.csproj
COPY AshPro.Api/ AshPro.Api/
RUN dotnet publish AshPro.Api/AshPro.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    Proxy__TrustForwardedHeaders=true
COPY --from=build /app .
# Built-in non-root user of the .NET images.
USER $APP_UID
EXPOSE 8080
# Railway injects PORT; default to 8080 elsewhere.
CMD ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet AshPro.Api.dll"]
