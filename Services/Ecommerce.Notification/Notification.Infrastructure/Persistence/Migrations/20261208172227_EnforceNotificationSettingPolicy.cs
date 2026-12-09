using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceNotificationSettingPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<bool>(
                name: "opt_in",
                table: "notification_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                oldClrType: typeof(bool),
                oldType: "boolean");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_settings_channel",
                table: "notification_settings",
                sql: "channel IN ('InApp', 'Email', 'Sms', 'AndroidPush')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_settings_marketing",
                table: "notification_settings",
                sql: "category = 'Marketing'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_settings_channel",
                table: "notification_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_settings_marketing",
                table: "notification_settings");

            migrationBuilder.AlterColumn<bool>(
                name: "opt_in",
                table: "notification_settings",
                type: "boolean",
                nullable: false,
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldDefaultValue: false);
        }
    }
}
