using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationPhaseTwo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notification_settings",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category = table.Column<string>(type: "text", nullable: false),
                    channel = table.Column<string>(type: "text", nullable: false),
                    opt_in = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_settings", x => new { x.user_id, x.category, x.channel });
                });

            migrationBuilder.CreateIndex(
                name: "ux_android_fid",
                table: "user_contacts",
                column: "address",
                unique: true,
                filter: "channel = 'AndroidPush'");
            migrationBuilder.Sql("""
                INSERT INTO notification_templates (id, template_key, channel, language, version, subject, body, is_active)
                VALUES
                  ('ef1cab26-69cb-4d29-aed1-ff12c7551ac1', 'password-reset', 'Email', 'vi', 1,
                   'Đặt lại mật khẩu', '<p>Bạn vừa yêu cầu đặt lại mật khẩu.</p><p><a href="{{resetUrl}}">Đặt lại mật khẩu</a></p>', true),
                  ('8ee752bc-2ae5-4acd-96e0-e68433fda13c', 'promo-code', 'Email', 'vi', 1,
                   'Mã ưu đãi dành cho bạn', '<p>Mã ưu đãi: <strong>{{code}}</strong></p>', true),
                  ('8ac3cfbb-fe25-4a88-a973-597c539ed98a', 'promo-code', 'AndroidPush', 'vi', 1,
                   'Bạn có mã ưu đãi', 'Sử dụng mã {{code}} khi đặt hàng.', true),
                  ('abed4ff7-851d-4a15-adc6-72887135c885', 'sms-promo', 'Sms', 'vi', 1,
                   'Mã ưu đãi', 'Mã ưu đãi của bạn: {{code}}.', true);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM notification_templates WHERE id IN (
                    'ef1cab26-69cb-4d29-aed1-ff12c7551ac1', '8ee752bc-2ae5-4acd-96e0-e68433fda13c',
                    '8ac3cfbb-fe25-4a88-a973-597c539ed98a', 'abed4ff7-851d-4a15-adc6-72887135c885');
                """);
            migrationBuilder.DropTable(
                name: "notification_settings");

            migrationBuilder.DropIndex(
                name: "ux_android_fid",
                table: "user_contacts");
        }
    }
}
