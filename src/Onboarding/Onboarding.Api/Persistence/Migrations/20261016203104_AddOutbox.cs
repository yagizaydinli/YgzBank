// =============================================================================
// Migration: AddOutbox (1.2)
// "dotnet ef migrations add AddOutbox" ile ÜRETİLDİ; açıklamalar sonradan eklendi.
// Giden kutusu tablosunu (outbox_messages) ve yalnız gönderilmemiş notları
// kapsayan kısmi indeksi (filter: "sent_at IS NULL") oluşturur.
// =============================================================================
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YgzBank.Onboarding.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    exchange = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    routing_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    // jsonb: geçerli JSON zorunlu; içinde sorgu yapılabilir.
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    // null = henüz gönderilmedi.
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.id);
                });

            // Kısmi indeks: yalnız sent_at IS NULL olan satırlar. Görevlinin
            // "bekleyen notlar" sorgusu tablo büyüse de hızlı kalır.
            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_unsent",
                table: "outbox_messages",
                column: "occurred_at",
                filter: "sent_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outbox_messages");
        }
    }
}
