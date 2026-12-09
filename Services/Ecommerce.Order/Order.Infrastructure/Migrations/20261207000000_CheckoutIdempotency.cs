using Microsoft.EntityFrameworkCore.Migrations;

namespace Order.Infrastructure.Migrations;

public partial class CheckoutIdempotency : Migration
{
    // Older installations used EnsureCreated and have no EF migration history.
    // The same additive upgrade can safely run on either schema.
    public const string UpgradeSql = """
        ALTER TABLE "OrderState" ADD COLUMN IF NOT EXISTS "PaymentUrl" text;
        ALTER TABLE "Orders"
            ADD COLUMN IF NOT EXISTS "IdempotencyKey" uuid,
            ADD COLUMN IF NOT EXISTS "CheckoutRequestHash" varchar(64),
            ADD COLUMN IF NOT EXISTS "CheckoutStatusCode" integer,
            ADD COLUMN IF NOT EXISTS "CheckoutResponseBody" text;
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_Orders_CustomerId_IdempotencyKey"
            ON "Orders" ("CustomerId", "IdempotencyKey");
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(UpgradeSql);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "PaymentUrl", table: "OrderState");
        migrationBuilder.DropIndex(name: "IX_Orders_CustomerId_IdempotencyKey", table: "Orders");
        migrationBuilder.DropColumn(name: "IdempotencyKey", table: "Orders");
        migrationBuilder.DropColumn(name: "CheckoutRequestHash", table: "Orders");
        migrationBuilder.DropColumn(name: "CheckoutStatusCode", table: "Orders");
        migrationBuilder.DropColumn(name: "CheckoutResponseBody", table: "Orders");
    }
}
