using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Authentication.Infrastructure.Data.Migrations.Application;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261209000200_SyncVerifiedSmsContacts")]
public sealed class SyncVerifiedSmsContacts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TEMP TABLE verified_sms_backfill ON COMMIT DROP AS
        SELECT gen_random_uuid() AS id, "Id" AS user_id, "PhoneNumber" AS address, now() AS verified_at
        FROM "AspNetUsers"
        WHERE "PhoneNumberConfirmed" AND "PhoneNumber" ~ '^\+[1-9][0-9]{7,14}$'
          AND "Id" ~* '^[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}$';

        INSERT INTO "OutboxState" ("OutboxId", "LockId", "Created")
        SELECT id, gen_random_uuid(), verified_at FROM verified_sms_backfill;

        INSERT INTO "OutboxMessage" ("OutboxId", "MessageId", "SentTime", "ContentType", "DestinationAddress", "MessageType", "Body")
        SELECT id, id, verified_at, 'application/vnd.masstransit+json', 'queue:notification.contacts',
            'urn:message:Notification.Contracts:VerifiedPhoneChanged',
            jsonb_build_object(
                'messageId', id, 'destinationAddress', 'queue:notification.contacts',
                'messageType', jsonb_build_array('urn:message:Notification.Contracts:VerifiedPhoneChanged'),
                'message', jsonb_build_object('userId', user_id, 'address', address, 'verifiedAt', verified_at),
                'sentTime', verified_at, 'headers', '{}'::jsonb)::text
        FROM verified_sms_backfill;
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Contacts already synchronized remain verified after application rollback.
    }
}
