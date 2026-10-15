# =============================================================================
# Onboarding servisinin image tarifi
# -----------------------------------------------------------------------------
# "Multi-stage build": iki aşama var.
#   1) build:   .NET SDK'sı (derleyici, ~800 MB) ile kodu derle.
#   2) runtime: yalnız çalıştırma ortamı (~230 MB) + derlenmiş çıktı.
# Son image'da derleyici ve kaynak kod YOK: daha küçük, daha hızlı indirilir ve
# saldırganın işine yarayacak araç sayısı daha az.
#
# Build context deponun köküdür (compose'ta "context: ."), bu yüzden COPY
# yolları köke göre yazılıdır.
# =============================================================================

# ---- 1. aşama: derleme --------------------------------------------------------
# SDK image'ı. "AS build" bu aşamaya isim verir; sonra ondan dosya kopyalayacağız.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

# Container içindeki çalışma klasörü. Sonraki komutlar burada çalışır.
WORKDIR /src

# Önce YALNIZ proje dosyasını ve SDK sabitleyicisini kopyala.
# Neden? Docker her satırın sonucunu katman (layer) olarak önbelleğe alır.
# Bağımlılık listesi (csproj) değişmedikçe aşağıdaki restore katmanı önbellekten
# gelir; yalnız .cs dosyası değiştirdiğinde paketler yeniden indirilmez.
COPY global.json ./
COPY src/Onboarding/Onboarding.Api/Onboarding.Api.csproj src/Onboarding/Onboarding.Api/

# NuGet paketlerini indir.
RUN dotnet restore src/Onboarding/Onboarding.Api/Onboarding.Api.csproj

# Şimdi kaynak kodun geri kalanını kopyala.
COPY src/Onboarding/Onboarding.Api/ src/Onboarding/Onboarding.Api/

# Release modunda derle ve çalıştırılabilir çıktıyı /app/publish'e koy.
# --no-restore: paketler yukarıda indirildi, tekrar deneme.
RUN dotnet publish src/Onboarding/Onboarding.Api/Onboarding.Api.csproj \
    -c Release -o /app/publish --no-restore

# ---- 2. aşama: çalıştırma -----------------------------------------------------
# Yalnız ASP.NET Core çalışma zamanını içeren küçük image.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

WORKDIR /app

# Derleme aşamasından YALNIZ derlenmiş çıktıyı al.
COPY --from=build /app/publish .

# Uygulamayı root olmayan kullanıcıyla çalıştır. .NET image'larında hazır
# gelen "app" kullanıcısının numarası APP_UID değişkenindedir.
# Neden? Uygulamada bir açık bulunursa saldırgan container içinde root yetkisi
# kazanmaz; dosya sistemini değiştirmesi ve container'dan kaçması zorlaşır.
USER $APP_UID

# Bu image 8080 portunu dinler (root olmayan kullanıcı 1024 altındaki portları
# açamaz, bu yüzden .NET 8+ varsayılanı 80 değil 8080). EXPOSE yalnız
# belgeleme amaçlıdır; portu dışarı açan compose'taki "ports" satırıdır.
EXPOSE 8080

# Container başladığında çalışacak komut.
ENTRYPOINT ["dotnet", "Onboarding.Api.dll"]
