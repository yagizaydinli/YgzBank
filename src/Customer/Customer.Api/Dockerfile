# =============================================================================
# Customer servisinin image tarifi.
# Onboarding'in Dockerfile'ı ile aynı yapı; her satırın açıklaması orada.
# Her servisin kendi Dockerfile'ı var: servisler bağımsız derlenip yayınlanır.
# =============================================================================

# ---- Derleme ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY src/Customer/Customer.Api/Customer.Api.csproj src/Customer/Customer.Api/
RUN dotnet restore src/Customer/Customer.Api/Customer.Api.csproj
COPY src/Customer/Customer.Api/ src/Customer/Customer.Api/
RUN dotnet publish src/Customer/Customer.Api/Customer.Api.csproj \
    -c Release -o /app/publish --no-restore

# ---- Migration bundle derleme ----
FROM build AS migrations-build
COPY dotnet-tools.json ./
RUN dotnet tool restore
RUN dotnet ef migrations bundle \
    --project src/Customer/Customer.Api/Customer.Api.csproj \
    --configuration Release \
    --output /app/efbundle

# ---- Migrator (tek seferlik iş) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS migrator
WORKDIR /app
COPY --from=migrations-build /app/efbundle .
USER $APP_UID
ENTRYPOINT ["./efbundle"]

# ---- Çalıştırma (son aşama = varsayılan hedef) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Customer.Api.dll"]
