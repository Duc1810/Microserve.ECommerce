using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Notification.Infrastructure.Persistence.Migrations;

[DbContext(typeof(NotificationDbContext))]
[Migration("20261209164100_AddOrderConfirmationSmsAndAndroidPushTemplates")]
public sealed class AddOrderConfirmationSmsAndAndroidPushTemplates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO notification_templates (id, template_key, channel, language, version, subject, body, is_active)
            VALUES
                ('21c85799-2616-4d7c-8308-dcc8b3aa158c', 'order-confirmation', 'Sms', 'vi', 1,
                 'Xác nhận đơn hàng', 'Don {{orderNumber}} da duoc tiep nhan. Tong {{total}} {{currency}}.', true),
                ('fa5ae016-2fe5-4b68-8bbe-4fd742fc31c5', 'order-confirmation', 'AndroidPush', 'vi', 1,
                 'Đã tiếp nhận đơn {{orderNumber}}', 'Tổng tiền {{total}} {{currency}}.', true)
            ON CONFLICT DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM notification_templates
            WHERE id IN ('21c85799-2616-4d7c-8308-dcc8b3aa158c', 'fa5ae016-2fe5-4b68-8bbe-4fd742fc31c5');
            """);
    }
}
