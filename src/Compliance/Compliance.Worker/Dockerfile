# =============================================================================
# Compliance worker'ın image tarifi. Yapı Onboarding'in Dockerfile'ı ile aynı
# (açıklamalar orada). İki fark:
#   - Migration aşaması yok: Compliance'ın (henüz) veritabanı yok.
#   - Çalıştırma image'ı "aspnet" değil "runtime": web sunucusu gerekmiyor;
#     daha küçük image, daha az kod, daha az saldırı yüzeyi.
# =============================================================================

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY src/Compliance/Compliance.Worker/Compliance.Worker.csproj src/Compliance/Compliance.Worker/
RUN dotnet restore src/Compliance/Compliance.Worker/Compliance.Worker.csproj
COPY src/Compliance/Compliance.Worker/ src/Compliance/Compliance.Worker/
RUN dotnet publish src/Compliance/Compliance.Worker/Compliance.Worker.csproj \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
# Port yok: bu servis HTTP isteği almıyor, yalnız RabbitMQ'ya bağlanıyor.
ENTRYPOINT ["dotnet", "Compliance.Worker.dll"]
