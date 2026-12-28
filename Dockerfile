# Logistic System API image.
#   docker build -t ashpro-api backend
# Works whether the repository root is backend/, the AshPro.Api folder itself, or a parent folder:
# the project file is located instead of assumed.
# Secrets (Database__Password, Jwt__Key, Smtp__*) are runtime environment variables, never build args.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN set -eu; \
    find . -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +; \
    project="$(find . -name AshPro.Api.csproj | head -n 1)"; \
    if [ -z "$project" ]; then \
        echo "AshPro.Api.csproj was not found. Files in the build context:" >&2; \
        find . -maxdepth 3 -not -path './.git*' >&2; \
        exit 1; \
    fi; \
    echo "Publishing $project"; \
    dotnet publish "$project" -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    Proxy__TrustForwardedHeaders=true
COPY --from=build /app .
# Built-in non-root user of the .NET images.
USER $APP_UID
EXPOSE 8080
# Railway and Render inject PORT; default to 8080 elsewhere.
CMD ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet AshPro.Api.dll"]
