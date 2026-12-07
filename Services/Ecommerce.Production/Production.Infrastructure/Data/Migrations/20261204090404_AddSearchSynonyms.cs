using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Production.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSearchSynonyms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SearchSynonyms",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    triggers = table.Column<List<string>>(type: "text[]", nullable: false),
                    target = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_search_synonyms", x => x.id);
                });

            migrationBuilder.InsertData(
                table: "SearchSynonyms",
                columns: new[] { "id", "is_active", "kind", "note", "target", "triggers", "updated_at" },
                values: new object[,]
                {
                    { 1, true, "Abbreviation", "seed", "junmai daiginjo", new List<string> { "jdg" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 2, true, "Abbreviation", "seed", "junmai ginjo", new List<string> { "jg" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 3, true, "Abbreviation", "seed", "daiginjo", new List<string> { "dg" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 4, true, "Abbreviation", "seed", "châteauneuf du pape", new List<string> { "cdp" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 5, true, "Abbreviation", "seed", "grand cru", new List<string> { "gc" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 6, true, "Abbreviation", "seed", "cabernet sauvignon", new List<string> { "cab" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 7, true, "Category", "seed", "Sake đạt giải thưởng", new List<string> { "giải thưởng", "đạt giải", "huy chương", "award", "awards", "medal" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 8, true, "Category", "seed", "Sản phẩm bán chạy", new List<string> { "bán chạy", "best seller", "bestseller", "nhiều người mua" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 9, true, "Category", "seed", "Dịp đặc biệt / Quà tặng", new List<string> { "quà", "tặng", "biếu", "gift", "sinh nhật", "mừng", "kỷ niệm", "tân gia", "tết" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 10, true, "Category", "seed", "Dành cho người mới", new List<string> { "người mới", "chưa uống bao giờ", "dễ uống", "beginner", "beginners", "mới tập uống", "lần đầu", "mới uống" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 11, true, "Category", "seed", "Sake uống ấm", new List<string> { "hâm", "uống ấm", "uống nóng", "warm" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 12, true, "Category", "seed", "Koshu (sake ủ lâu năm)", new List<string> { "ủ", "lâu năm", "lão hóa", "lão hoá", "aged" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 13, true, "Category", "seed", "Vị ngọt", new List<string> { "ngọt", "ngọt ngào", "sweet" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 14, true, "Category", "seed", "Nhẹ nhàng & Tinh tế", new List<string> { "nhẹ", "thanh", "thanh nhẹ", "dịu", "nhẹ nhàng", "light" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 15, true, "Category", "seed", "Vị khô", new List<string> { "khô", "dry", "ít ngọt" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 16, true, "Category", "seed", "Champagne & Sparkling", new List<string> { "sủi", "sủi bọt", "bubbly" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 17, true, "Expansion", "seed", "hải sản", new List<string> { "hải sản", "ốc", "sò", "hàu", "nghêu", "tôm", "cua", "ghẹ", "mực", "đồ biển", "seafood", "oyster" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 18, true, "Expansion", "seed", "thịt bò steak", new List<string> { "bò", "bít tết", "steak", "thịt đỏ" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 19, true, "Expansion", "seed", "phô mai", new List<string> { "phô mai", "cheese" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 20, true, "Expansion", "seed", "khai vị", new List<string> { "khai vị", "trước bữa ăn", "aperitif" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 21, true, "Filler", "seed", null, new List<string> { "chai", "nào", "loại", "cho", "với", "được", "hợp", "mua", "mình", "tôi", "gì", "những", "các", "một", "là", "thì", "và", "để", "có", "không", "nên", "ạ", "nhé", "ăn", "uống", "cần", "muốn", "tìm", "nhất", "rượu", "tại", "ở", "của", "từ", "trong", "về", "năm" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 22, true, "Filler", "seed", null, new List<string> { "which", "what", "for", "with", "the", "a", "to", "in", "from" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.CreateIndex(
                name: "ix_search_synonyms_is_active",
                table: "SearchSynonyms",
                column: "is_active");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SearchSynonyms");
        }
    }
}
