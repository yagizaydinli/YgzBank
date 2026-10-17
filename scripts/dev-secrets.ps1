# =============================================================================
# dev-secrets.ps1: Yerel debug için parolaları user secrets'a yazar.
# -----------------------------------------------------------------------------
# Neden? VS Code'da (Docker dışında) çalışan bir servis de PostgreSQL ve
# RabbitMQ parolalarına ihtiyaç duyar. Bu parolaları launchSettings.json ya da
# appsettings.json'a yazsaydık git'e girerdi. User secrets ise bilgisayarındaki
# ayrı bir klasörde durur (%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>);
# depoya ve Docker image'ına girmez. ASP.NET Core, Development ortamında bu
# klasörü otomatik okur.
#
# Tek kaynak .env: parolalar oradan okunur, burada hiçbir parola yazılı değil.
# .env'deki bir parolayı değiştirirsen bu betiği tekrar çalıştır.
#
# Kullanım (deponun kökünden):
#   powershell -ExecutionPolicy Bypass -File scripts\dev-secrets.ps1
# =============================================================================

# Bir hata olursa devam etme, dur.
$ErrorActionPreference = 'Stop'

# Deponun kökü: bu betiğin bir üst klasörü.
$root = Split-Path -Parent $PSScriptRoot
$envFile = Join-Path $root '.env'
if (-not (Test-Path $envFile)) {
    throw ".env bulunamadi: $envFile. Once: Copy-Item .env.example .env"
}

# .env dosyasını oku: "ANAHTAR=deger" satırlarını bir sözlüğe koy.
# Boş satırları ve # ile başlayan yorumları atla.
$envValues = @{}
foreach ($line in Get-Content $envFile -Encoding UTF8) {
    $trimmed = $line.Trim()
    if ($trimmed -eq '' -or $trimmed.StartsWith('#')) { continue }
    $parts = $trimmed.Split('=', 2)
    if ($parts.Count -eq 2) { $envValues[$parts[0].Trim()] = $parts[1].Trim() }
}

# Gerekli bir değer eksikse anlaşılır bir hatayla dur.
function Get-EnvValue([string]$name) {
    if (-not $envValues.ContainsKey($name) -or [string]::IsNullOrWhiteSpace($envValues[$name])) {
        throw ".env icinde $name tanimli degil."
    }
    return $envValues[$name]
}

# PostgreSQL bilgisayara hangi porttan açık (varsayılan 5432).
$pgPort = if ($envValues.ContainsKey('POSTGRES_HOST_PORT')) { $envValues['POSTGRES_HOST_PORT'] } else { '5432' }

# Bir projenin user secrets deposuna bir değer yaz.
# Değerin kendisini ekrana YAZMIYORUZ; yalnız hangi anahtarın ayarlandığını.
function Set-Secret([string]$project, [string]$key, [string]$value) {
    $output = & dotnet user-secrets set $key $value --project (Join-Path $root $project) 2>&1
    if ($LASTEXITCODE -ne 0) { throw "user-secrets hatasi ($project, $key): $output" }
    Write-Host "  $key ayarlandi"
}

Write-Host 'Onboarding'
Set-Secret 'src/Onboarding/Onboarding.Api' 'ConnectionStrings:Onboarding' `
    "Host=localhost;Port=$pgPort;Database=onboarding;Username=onboarding_app;Password=$(Get-EnvValue 'ONBOARDING_DB_PASSWORD');Gss Encryption Mode=Disable"
Set-Secret 'src/Onboarding/Onboarding.Api' 'RabbitMq:Password' (Get-EnvValue 'ONBOARDING_MQ_PASSWORD')

Write-Host 'Customer'
Set-Secret 'src/Customer/Customer.Api' 'ConnectionStrings:Customer' `
    "Host=localhost;Port=$pgPort;Database=customer;Username=customer_app;Password=$(Get-EnvValue 'CUSTOMER_DB_PASSWORD');Gss Encryption Mode=Disable"

Write-Host 'Compliance'
Set-Secret 'src/Compliance/Compliance.Worker' 'RabbitMq:Password' (Get-EnvValue 'COMPLIANCE_MQ_PASSWORD')

Write-Host 'Tamam. Parolalar user secrets''ta; depoya girmez.'
