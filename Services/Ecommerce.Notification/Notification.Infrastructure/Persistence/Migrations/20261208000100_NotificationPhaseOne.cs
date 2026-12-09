using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace Notification.Infrastructure.Persistence.Migrations;



public sealed partial class NotificationPhaseOne : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Reuse legacy inbox IDs and read receipts. The old email subsystem has its own table.
        migrationBuilder.Sql("""
            ALTER TABLE "Notifications" RENAME TO inbox_messages;
            ALTER TABLE inbox_messages RENAME CONSTRAINT pk_notifications TO pk_inbox_messages;
            ALTER TABLE inbox_messages RENAME COLUMN message TO body;

            CREATE TABLE notifications (
                id uuid PRIMARY KEY, user_id uuid NOT NULL, type_key text NOT NULL,
                category text NOT NULL, priority text NOT NULL, deduplication_key text NOT NULL,
                payload_hash text NOT NULL, parameters jsonb NOT NULL, created_at timestamptz NOT NULL
            );
            CREATE UNIQUE INDEX ix_notifications_user_id_deduplication_key
                ON notifications (user_id, deduplication_key);

            ALTER TABLE inbox_messages ADD COLUMN notification_id uuid REFERENCES notifications(id);
            CREATE UNIQUE INDEX ix_inbox_messages_user_id_notification_id ON inbox_messages (user_id, notification_id);

            CREATE TABLE notification_deliveries (
                id uuid PRIMARY KEY, notification_id uuid NOT NULL REFERENCES notifications(id) ON DELETE CASCADE,
                channel text NOT NULL, priority text NOT NULL, recipient text, subject text, body text,
                status text NOT NULL CHECK (status IN ('Queued', 'Sent', 'Failed', 'Suppressed')),
                attempts integer NOT NULL DEFAULT 0 CHECK (attempts >= 0), last_attempt_at timestamptz,
                provider_message_id text, last_error text, created_at timestamptz NOT NULL, sent_at timestamptz
            );
            CREATE UNIQUE INDEX ix_notification_deliveries_notification_id_channel
                ON notification_deliveries (notification_id, channel);

            CREATE TABLE user_contacts (
                id uuid PRIMARY KEY, user_id uuid NOT NULL, channel text NOT NULL, address text NOT NULL,
                verified_at timestamptz, is_primary boolean NOT NULL
            );
            CREATE UNIQUE INDEX ix_user_contacts_user_id_channel_address ON user_contacts (user_id, channel, address);
            CREATE UNIQUE INDEX ix_user_contacts_user_id_channel ON user_contacts (user_id, channel) WHERE is_primary;

            CREATE TABLE notification_templates (
                id uuid PRIMARY KEY, template_key text NOT NULL, channel text NOT NULL,
                language text NOT NULL, version integer NOT NULL CHECK (version > 0),
                subject text NOT NULL, body text NOT NULL, is_active boolean NOT NULL
            );
            CREATE UNIQUE INDEX ix_notification_templates_template_key_channel_language_version
                ON notification_templates (template_key, channel, language, version);
            CREATE UNIQUE INDEX ix_notification_templates_template_key_channel_language
                ON notification_templates (template_key, channel, language) WHERE is_active;
            INSERT INTO notification_templates (id, template_key, channel, language, version, subject, body, is_active)
            VALUES
               ('d10c0e16-ecdb-4d05-ad44-28086af24ed3', 'order-confirmation', 'InApp', 'vi', 1,
                'Đã nhận đơn {{orderNumber}}', 'Đơn {{orderNumber}} đã được tạo. Tổng tiền: {{total}} {{currency}}.', true),
               ('d4aeafcf-4832-4d5e-92a5-d2f8a669b631', 'order-confirmation', 'Email', 'vi', 1,
                'Đã nhận đơn {{orderNumber}}', '<p>Đơn {{orderNumber}} đã được tạo. Tổng tiền: {{total}} {{currency}}.</p>', true);
            """);

            migrationBuilder.CreateTable(
                name: "inbox_state",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lock_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_version = table.Column<byte[]>(type: "bytea", rowVersion: true, nullable: true),
                    received = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    receive_count = table.Column<int>(type: "integer", nullable: false),
                    expiration_time = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    consumed = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    delivered = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    last_sequence_number = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_state", x => x.id);
                    table.UniqueConstraint("ak_inbox_state_message_id_consumer_id", x => new { x.message_id, x.consumer_id });
                });

            migrationBuilder.CreateTable(
                name: "outbox_state",
                columns: table => new
                {
                    outbox_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lock_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_version = table.Column<byte[]>(type: "bytea", rowVersion: true, nullable: true),
                    created = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    delivered = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    last_sequence_number = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_state", x => x.outbox_id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_message",
                columns: table => new
                {
                    sequence_number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    enqueue_time = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    sent_time = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    headers = table.Column<string>(type: "text", nullable: true),
                    properties = table.Column<string>(type: "text", nullable: true),
                    inbox_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    inbox_consumer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    outbox_id = table.Column<Guid>(type: "uuid", nullable: true),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_type = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    message_type = table.Column<string>(type: "text", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    initiator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    destination_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    response_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    fault_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    expiration_time = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_message", x => x.sequence_number);
                    table.ForeignKey(
                        name: "fk_outbox_message_inbox_state_inbox_message_id_inbox_consumer_",
                        columns: x => new { x.inbox_message_id, x.inbox_consumer_id },
                        principalTable: "inbox_state",
                        principalColumns: new[] { "message_id", "consumer_id" });
                    table.ForeignKey(
                        name: "fk_outbox_message_outbox_state_outbox_id",
                        column: x => x.outbox_id,
                        principalTable: "outbox_state",
                        principalColumn: "outbox_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_inbox_state_delivered",
                table: "inbox_state",
                column: "delivered");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_enqueue_time",
                table: "outbox_message",
                column: "enqueue_time");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_expiration_time",
                table: "outbox_message",
                column: "expiration_time");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_inbox_message_id_inbox_consumer_id_sequence_",
                table: "outbox_message",
                columns: new[] { "inbox_message_id", "inbox_consumer_id", "sequence_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_outbox_id_sequence_number",
                table: "outbox_message",
                columns: new[] { "outbox_id", "sequence_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_state_created",
                table: "outbox_state",
                column: "created");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the pre-release backup to roll back this migration.");
}
