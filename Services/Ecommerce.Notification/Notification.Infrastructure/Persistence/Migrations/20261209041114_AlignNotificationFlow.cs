using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AlignNotificationFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                table: "user_contacts",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM email_deliveries WHERE status = 'Pending') THEN
                        RAISE EXCEPTION 'Drain pending legacy email jobs before switching to the RabbitMQ workflow';
                    END IF;
                END $$;

                INSERT INTO notification_templates (id, template_key, channel, language, version, subject, body, is_active)
                VALUES
                  ('d5233ae9-ebf4-4dde-863e-0e1f166fe6eb', 'registration-confirmation', 'Email', 'vi', 1,
                   'Xác nhận địa chỉ email', '<p><a href="{{confirmUrl}}">Xác nhận email của bạn</a></p>', true),
                  ('6213072c-610d-48bf-b40d-accc39603d7f', 'campaign', 'Email', 'vi', 1,
                   '{{title}}', '<p>{{body}}</p>', true),
                  ('591db8bc-5849-422a-acb5-8930d176ccc8', 'campaign', 'AndroidPush', 'vi', 1,
                   '{{title}}', '{{body}}', true),
                  ('316ac2a5-b358-49a1-9e20-22e36b4d13a2', 'campaign', 'InApp', 'vi', 1,
                   '{{title}}', '{{body}}', true);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM notification_templates WHERE id IN (
                    'd5233ae9-ebf4-4dde-863e-0e1f166fe6eb', '6213072c-610d-48bf-b40d-accc39603d7f',
                    '591db8bc-5849-422a-acb5-8930d176ccc8', '316ac2a5-b358-49a1-9e20-22e36b4d13a2');
                """);
            migrationBuilder.DropColumn(
                name: "created_at",
                table: "user_contacts");
        }
    }
}
