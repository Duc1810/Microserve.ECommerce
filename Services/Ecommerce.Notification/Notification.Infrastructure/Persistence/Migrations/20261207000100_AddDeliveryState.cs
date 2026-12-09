using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notification.Data.Migrations;

public partial class AddDeliveryState : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "Notifications" ADD COLUMN source_order_id uuid, ADD COLUMN pushed_at timestamp without time zone;
            CREATE UNIQUE INDEX ix_notifications_source_order_id ON "Notifications" (source_order_id);
            CREATE TABLE email_deliveries (
                id text CONSTRAINT pk_email_deliveries PRIMARY KEY,
                payload_hash text NOT NULL,
                recipient text NOT NULL,
                subject text NOT NULL,
                body text NOT NULL,
                status text NOT NULL,
                attempts integer NOT NULL,
                next_attempt_at timestamp without time zone NOT NULL,
                sent_at timestamp without time zone,
                last_error text
            );
            CREATE INDEX ix_email_deliveries_status_next_attempt_at ON email_deliveries (status, next_attempt_at);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("email_deliveries");
        migrationBuilder.DropColumn("source_order_id", "Notifications");
        migrationBuilder.DropColumn("pushed_at", "Notifications");
    }
}
