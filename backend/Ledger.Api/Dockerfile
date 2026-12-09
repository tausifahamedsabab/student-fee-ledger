# Student Fee Ledger API — multi-stage .NET 10 build.
# Build context is the repository root (see docker-compose.yml):
#   docker build -f backend/Ledger.Api/Dockerfile -t sfl-api .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first (layer-cached unless a project file changes).
COPY backend/src/Ledger.Domain/Ledger.Domain.csproj backend/src/Ledger.Domain/
COPY backend/src/Ledger.Application/Ledger.Application.csproj backend/src/Ledger.Application/
COPY backend/src/Ledger.Infrastructure/Ledger.Infrastructure.csproj backend/src/Ledger.Infrastructure/
COPY backend/src/Ledger.Api/Ledger.Api.csproj backend/src/Ledger.Api/
RUN dotnet restore backend/src/Ledger.Api/Ledger.Api.csproj

COPY backend/src/ backend/src/
RUN dotnet publish backend/src/Ledger.Api/Ledger.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
USER app
ENTRYPOINT ["dotnet", "Ledger.Api.dll"]
