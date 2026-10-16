// =============================================================================
// Migration: AddNationalIdIndex (0.4)
// -----------------------------------------------------------------------------
// "dotnet ef migrations add AddNationalIdIndex" ile ÜRETİLDİ; açıklamalar sonradan
// eklendi. İkinci migration'ımız: InitialCreate'e DOKUNMADAN, onun üstüne yeni
// bir değişiklik ekliyor. Migrator bir sonraki çalışmasında yalnız bunu uygular,
// çünkü InitialCreate __EFMigrationsHistory tablosunda zaten kayıtlı.
//
// Not: Büyük ve canlı bir tabloda CREATE INDEX, yazma işlemlerini indeks
// oluşana kadar bekletir. Üretimde böyle tablolarda "CREATE INDEX CONCURRENTLY"
// tercih edilir. Bizim tablomuz küçük olduğu için şimdilik gerek yok.
// =============================================================================
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YgzBank.Onboarding.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNationalIdIndex : Migration
    {
        // Up: applications.national_id sütununa indeks ekle.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_applications_national_id",
                table: "applications",
                column: "national_id");
        }

        // Down: indeksi kaldır (veri kaybı yok, yalnız arama yavaşlar).
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_applications_national_id",
                table: "applications");
        }
    }
}
