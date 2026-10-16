// =============================================================================
// Migration: InitialCreate (Customer servisi)
// "dotnet ef migrations add" ile ÜRETİLDİ. Migration kavramının açıklaması
// Onboarding'deki InitialCreate dosyasında. Burada yeni olan: CreateIndex'teki
// "unique: true", yani aynı TCKN ile ikinci müşteri kaydını veritabanının
// reddetmesi.
// =============================================================================
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YgzBank.Customer.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    national_id = table.Column<string>(type: "character(11)", fixedLength: true, maxLength: 11, nullable: false),
                    first_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    last_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customers", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_customers_national_id",
                table: "customers",
                column: "national_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customers");
        }
    }
}
