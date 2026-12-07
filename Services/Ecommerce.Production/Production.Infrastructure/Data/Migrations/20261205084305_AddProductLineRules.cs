using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Production.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductLineRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "SearchSynonyms",
                columns: new[] { "id", "is_active", "kind", "note", "target", "triggers", "updated_at" },
                values: new object[,]
                {
                    { 23, true, "ProductLine", "seed", "sake", new List<string> { "sake", "rượu sake", "nihonshu", "rượu nhật" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { 24, true, "ProductLine", "seed", "vang", new List<string> { "vang", "rượu vang", "wine" }, new DateTime(2026, 12, 4, 0, 0, 0, 0, DateTimeKind.Utc) }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 23);

            migrationBuilder.DeleteData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 24);

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 1,
                column: "triggers",
                value: new List<string> { "jdg" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 2,
                column: "triggers",
                value: new List<string> { "jg" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 3,
                column: "triggers",
                value: new List<string> { "dg" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 4,
                column: "triggers",
                value: new List<string> { "cdp" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 5,
                column: "triggers",
                value: new List<string> { "gc" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 6,
                column: "triggers",
                value: new List<string> { "cab" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 7,
                column: "triggers",
                value: new List<string> { "giải thưởng", "đạt giải", "huy chương", "award", "awards", "medal" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 8,
                column: "triggers",
                value: new List<string> { "bán chạy", "best seller", "bestseller", "nhiều người mua" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 9,
                column: "triggers",
                value: new List<string> { "quà", "tặng", "biếu", "gift" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 10,
                column: "triggers",
                value: new List<string> { "người mới", "chưa uống bao giờ", "dễ uống", "beginner", "beginners", "mới tập uống", "lần đầu", "mới uống" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 11,
                column: "triggers",
                value: new List<string> { "hâm", "uống ấm", "uống nóng", "warm" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 12,
                column: "triggers",
                value: new List<string> { "ủ", "lâu năm", "lão hóa", "lão hoá", "aged" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 13,
                column: "triggers",
                value: new List<string> { "ngọt", "ngọt ngào", "sweet" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 14,
                column: "triggers",
                value: new List<string> { "nhẹ", "thanh", "thanh nhẹ", "dịu", "nhẹ nhàng", "light" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 15,
                column: "triggers",
                value: new List<string> { "khô", "dry", "ít ngọt" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 16,
                column: "triggers",
                value: new List<string> { "sinh nhật", "mừng", "kỷ niệm", "tân gia", "tết" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 17,
                column: "triggers",
                value: new List<string> { "hải sản", "ốc", "sò", "hàu", "nghêu", "tôm", "cua", "ghẹ", "mực", "đồ biển", "seafood", "oyster" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 18,
                column: "triggers",
                value: new List<string> { "bò", "bít tết", "steak", "thịt đỏ" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 19,
                column: "triggers",
                value: new List<string> { "phô mai", "cheese" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 20,
                column: "triggers",
                value: new List<string> { "khai vị", "trước bữa ăn", "aperitif" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 21,
                column: "triggers",
                value: new List<string> { "chai", "nào", "loại", "cho", "với", "được", "hợp", "mua", "mình", "tôi", "gì", "những", "các", "một", "là", "thì", "và", "để", "có", "không", "nên", "ạ", "nhé", "ăn", "uống", "cần", "muốn", "tìm", "nhất", "rượu", "tại", "ở", "của", "từ", "trong", "về", "năm" });

            migrationBuilder.UpdateData(
                table: "SearchSynonyms",
                keyColumn: "id",
                keyValue: 22,
                column: "triggers",
                value: new List<string> { "which", "what", "for", "with", "the", "a", "to", "in", "from" });
        }
    }
}
