// =============================================================================
// Migration: InitialCreate
// -----------------------------------------------------------------------------
// Bu dosyayı "dotnet ef migrations add InitialCreate" komutu ÜRETTİ; açıklamaları
// sonradan ekledik. Migration, veritabanı şemasının bir sürümden ötekine nasıl
// geçeceğinin tarifidir. Dosya adındaki zaman damgası (20261016141934) sırayı
// belirler: migration'lar her zaman bu sırayla uygulanır.
//
// EF, uyguladığı migration'ları veritabanında "__EFMigrationsHistory" tablosuna
// yazar. Bu sayede bir migration iki kez uygulanmaz; migrator her çalıştığında
// yalnız eksik olanları uygular.
//
// Kural: Bir kez paylaşılmış (commit edilmiş, başka ortamda uygulanmış) bir
// migration dosyası DEĞİŞTİRİLMEZ. Değişiklik gerekiyorsa yeni bir migration eklenir.
// =============================================================================
using System;
using Microsoft.EntityFrameworkCore.Migrations;

// Üretilen kodda nullable uyarıları kapalı; EF kendi kodunu böyle üretir.
#nullable disable

namespace YgzBank.Onboarding.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        // Up: şemayı bir sonraki sürüme taşır. Burada "applications" tablosunu oluşturur.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "applications",
                columns: table => new
                {
                    // uuid: PostgreSQL'in Guid karşılığı (128 bit).
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    // character varying(50): en fazla 50 karakterlik metin.
                    first_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    last_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    // character(11): tam 11 karakterlik sabit uzunluklu metin.
                    national_id = table.Column<string>(type: "character(11)", fixedLength: true, maxLength: 11, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    phone = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    // Saat dilimi bilgisiyle zaman. PostgreSQL bunu UTC olarak saklar.
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    // Birincil anahtar kısıtı: id benzersiz olmak zorunda ve
                    // otomatik olarak indekslenir (id ile arama hızlı).
                    table.PrimaryKey("PK_applications", x => x.id);
                });
        }

        // Down: Up'ın yaptığını geri alır (tabloyu siler). Yalnız bilinçli bir
        // geri dönüşte kullanılır; üretimde veri kaybı demektir.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "applications");
        }
    }
}
