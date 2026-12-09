# Phase 1 - Order Delivery Foundation

Reviewed on 2026-12-09. This document preserves the approved historical MVP milestone: accept `order.created`, persist deliveries atomically, and send through InApp and Email. The current implementation has already expanded the catalog to four channels in [Phase 2](02-policy-channels-rollout.md). Do not reduce the current catalog to two channels when following these stages.

Current source root: `Services/Ecommerce.Notification/`. Application uses `Features/Commands`, `Features/Queries`, `Commons`, and `Abstractions`. Infrastructure uses the existing BuildingBlocks `AddMessageBroker`; it does not own a separate RabbitMQ connection setup. See the [current architecture](../README.md#1-source-structure-and-ownership).

## Deliverable and architecture

The milestone establishes two durable handoffs: Order DB to ingress, then Notification DB to the selected delivery queue. A successful ingress acknowledgement means the request and outgoing work were committed, not that an external provider already sent a message.

```text
OrderNotification.StageAsync
  -> order + receipt + business event + notification in one SaveChangesAsync
  -> Order Outbox relay -> notification.critical
  -> NotificationRequestedConsumer -> AcceptNotificationHandler
  -> commit notification + selected deliveries + Notification EF Outbox
  -> Outbox relay -> send.inapp / send.email.critical
  -> SendDeliveryConsumer -> SendDeliveryHandler -> SenderFactory
       |-- InAppSender -> inbox_messages -> SignalR
       `-- EmailSender -> SMTP
```

The diagram shows the historical two-channel scope. Current `order.created` also stages SMS/Android commands when contacts are eligible. Rendering and recipient resolution happen during acceptance; the sender uses the saved snapshots.

## Stage 1.1 - Contracts, persistence, and producer

| Source location | Responsibility / important fields |
|---|---|
| `Notification.Contracts/NotificationRequested.cs` | Producer message: NotificationId, TypeKey, UserId, DeduplicationKey, CorrelationId, OccurredAtUtc, Parameters. |
| `Notification.Contracts/SendDelivery.cs` | Internal command: DeliveryId only. |
| `Notification.Contracts/NotificationQueues.cs` | Shared queue names, priority, and routing helpers. |
| `Notification.Application/Commons/NotificationTypeCatalog.cs` | Resolves Category, Priority, Channels, TemplateKey from TypeKey. |
| `Notification.Infrastructure/Persistence/` | DbContext, entity configurations, business constraints, and Outbox tables. |
| Order `Order.Application/Commons/OrderNotification.cs` | Builds one request from the order and stages it through the Order bus Outbox. |

The historical milestone introduced five business tables. Phase 2 adds `notification_settings`; the current schema contains all six. The [data dictionary](../README.md#8-data-dictionary-and-constraints) is authoritative for actual types and fields, including the legacy inbox representation.

| Table | Fields used by this milestone | Required protection |
|---|---|---|
| `notifications` | id, user_id, type_key, category, priority, deduplication_key, payload_hash, parameters, created_at | PK id; unique user/deduplication key. |
| `notification_deliveries` | id, notification_id, channel, priority, recipient, subject, body, status, attempts, last_attempt_at, provider_message_id, last_error, created_at, sent_at | FK to notification; unique notification/channel; attempts default 0. |
| `inbox_messages` | id, notification_id, user_id, title, body, is_read, read_at, created_at | Unique user/notification. Historical ID is integer; user ID is string. |
| `user_contacts` | id, user_id, channel, address, verified_at, created_at, is_primary | Unique user/channel/address and one primary contact per user/channel. |
| `notification_templates` | id, template_key, channel, language, version, subject, body, is_active | Unique version; at most one active version per key/channel/language. |

Order uses `order.Id` as NotificationId and `order:{order.Id:D}:created` as DeduplicationKey. It supplies the order name as `orderNumber`, the total, and currency `VND`. It stages the request to `notification.critical` in the same transaction as the order/receipt and business event; the relay publishes only after commit.

Example wire request:

```json
{
  "notificationId": "ba93404c-9d52-469f-8ff6-aff73ecca102",
  "typeKey": "order.created",
  "userId": "fd2bd599-3dd0-4e19-a07b-f44f61f79744",
  "deduplicationKey": "order:ba93404c-9d52-469f-8ff6-aff73ecca102:created",
  "correlationId": "checkout-1001",
  "occurredAtUtc": "2026-12-09T09:00:00Z",
  "parameters": { "orderNumber": "O-1001", "total": 350000, "currency": "VND" }
}
```

Stage exit check: rolling back checkout leaves no committed order, receipt, or outgoing messages from that transaction. If the relay stops after commit, the saved outgoing request remains available for later delivery.

## Stage 1.2 - Accept the request and create deliveries atomically

Source directory: `Notification.Application/Features/Commands/AcceptNotification/`.

| Order | File / method | Behavior |
|---|---|---|
| 1 | `NotificationRequestedConsumer.Consume` | Receives `context.Message`; delegates to the handler; translates invalid/conflict results into broker faults. |
| 2 | `NotificationRequestValidator`, `PayloadHasher.Compute` | Validate structure/catalog and payload limits; sort top-level parameter keys and compute the TypeKey/parameter hash. |
| 3 | `BeginAcceptanceAsync`, `LockAcceptanceAsync` | Join the consumer transaction and acquire transaction advisory locks for notification ID and business key. |
| 4 | `FindExistingResultAsync` | Same business key/hash: Duplicate. Different content or reused ID/business key: Conflict. |
| 5 | `BuildNotification`, `AddDeliveryAsync` | Create the notification and one delivery per catalog channel. Resolve recipient and render content through the current rule pipeline. |
| 6 | `DeliveryPublisher.StageAsync`, `SaveChangesAsync` | Stage commands only for Queued deliveries, using MessageId=DeliveryId; commit rows and commands together through EF Outbox. |

Current rule order is SettingRule -> ContactRule -> RateLimitRule -> RenderRule. Order is Transactional, so settings do not require a Marketing opt-in. InApp receives the user ID; Email requires a primary verified address. Missing contact produces a delivery with `Suppressed/no_verified_contact`, zero attempts, and no outgoing command for that channel.

A returned suppression reason stops one channel. An exception, such as a missing template parameter, aborts the whole acceptance transaction. Handler validation logs and returns `InvalidRequest`; the consumer faults it instead of acknowledging failure as success.

Stage exit checks:

1. Deliver two ingress messages with different broker MessageIds but the same business key and payload. Only one notification and one delivery per catalog channel may exist.
2. Change `total` while retaining the same business key. Acceptance must conflict and preserve the first saved request.
3. Force a DB rollback before completion. No outgoing command from that transaction may reach a channel queue.
4. In the historical baseline, valid InApp/Email contacts yielded two deliveries. In today's catalog, expect four rows; absent SMS/Android contacts yield two suppressed rows and only two outgoing commands.

## Stage 1.3 - Send, retry, and expose the inbox

| Source | Responsibility |
|---|---|
| `Notification.API/Program.cs` | Select roles; register Application and Infrastructure separately. |
| `Notification.Infrastructure/DependencyInjection.cs` | Register DB, Redis, senders and shared RabbitMQ setup. |
| `Notification.Infrastructure/Messaging/NotificationEndpoints.cs` | Register receive endpoints, consumer Outbox, retry, concurrency, and prefetch. |
| `SendDeliveryConsumer.cs` | Forward DeliveryId to `Features/Commands/SendDelivery/SendDeliveryHandler.cs`. |
| `SendDeliveryHandler.cs` | Lock, load, count attempts, recheck permission, select sender, and persist outcome. |
| `Senders/SenderFactory.cs` | Resolve the sender and apply logging/circuit-breaker decorators. |
| `Senders/InAppSender.cs`, `Senders/EmailSender.cs` | Persist the inbox and attempt SignalR, or send saved content through SMTP. |
| `InboxController.cs` | Call `Features/Queries/ListInbox` and `Features/Commands/MarkRead` for the authenticated user. |

For each command, acquire the PostgreSQL session advisory lock before reading the delivery. Return for a terminal/missing row. Save Attempts and LastAttemptAt before provider I/O, then use the recipient/content snapshot with a 20-second timeout. Success becomes Sent; transient failure keeps Queued and throws for retry; permanent failure or exhausted budget becomes Failed. Suppression is terminal for the delivery.

Critical endpoints allow four attempts with 2/4/8-second retry delays. `UseMessageRetry` holds an endpoint slot while waiting. A session lock spans the attempt, but there is no explicit DB write transaction held open during SMTP. No delivery polling worker or `next_retry_at` column is required.

The InApp insert is protected by the user/notification unique key. An offline client or failed SignalR push can still read the persisted inbox through HTTP. Repeated mark-read requests preserve the original read timestamp. SMTP can duplicate a send if it accepts mail before the worker crashes without recording Sent.

## Acceptance checks and handoff

| Scenario | Required result |
|---|---|
| SMTP fails once, then succeeds | Email Sent with two processing attempts; InApp can complete independently. |
| No verified email | Email Suppressed/no_verified_contact with zero attempts; InApp remains eligible. |
| Email changes after acceptance | Retry uses the saved recipient, not the new address. |
| Duplicate command after Sent | No extra attempt or provider call. |
| Concurrent commands for the same InApp delivery | One inbox row; the lock serializes processing. |
| Provider fails through the budget | Failed with the final error; no fifth provider attempt on a later delivery of the command. |
| Another user marks an inbox item | The item is not modified. |
| Router commits while relay is stopped | Restarted relay can forward committed outgoing commands. |

Run the stages in order: establish contracts/schema and producer consistency, then acceptance atomicity, then delivery/API behavior. Use isolated PostgreSQL, RabbitMQ, Redis, and controlled provider doubles for full integration tests. Real SMTP credential/TLS validation is a rollout check. The latest local smoke checks are listed in the main document; this table does not claim that every failure-injection or real-provider scenario has already been executed.
