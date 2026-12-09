# Notification Service - Architecture and Technical Specification

Reviewed against the current code on 2026-12-09. Source root: `Services/Ecommerce.Notification/`.

Target migration: [Kafka-only high-level design](kafka-high-level-design.md). It specifies Kafka ingress and one delivery topic per channel. Implementation is pending; the sections below describe the existing RabbitMQ runtime.

The service accepts a notification request, records one delivery per catalog channel, and sends each eligible delivery independently. For `order.created`, the current catalog selects InApp, Email, SMS, and Android Push. A channel without an eligible recipient is recorded as `Suppressed`; it does not prevent the other channels from being queued.

## 1. Source structure and ownership

```text
Services/Ecommerce.Notification/
|-- Notification.Contracts/
|   |-- NotificationRequested.cs      NotificationRequested and verified-contact events
|   |-- SendDelivery.cs               Internal command containing DeliveryId
|   `-- NotificationQueues.cs         Queue names and NotificationPriority
|-- Notification.Domain/
|   |-- Entities/                     Notification, NotificationDelivery, InboxMessage,
|   |                                 UserContact, NotificationSetting, NotificationTemplate
|   `-- Enums/                        Channel, DeliveryStatus, NotificationCategory
|-- Notification.Application/
|   |-- Features/
|   |   |-- Commands/
|   |   |   |-- AcceptNotification/    Handler, validator, payload hasher, DeliveryContext
|   |   |   |   `-- Rules/             Pipeline, SettingRule, ContactRule, RateLimitRule, RenderRule
|   |   |   |-- SendDelivery/          SendDeliveryHandler
|   |   |   |-- MarkRead/              MarkReadHandler
|   |   |   |-- UpdateSetting/         UpdateSettingHandler
|   |   |   `-- ManageAndroidDevice/   AndroidDeviceRegistration
|   |   `-- Queries/
|   |       |-- ListInbox/             ListInboxHandler
|   |       `-- GetSettings/           GetSettingsHandler
|   |-- Commons/                      Catalog, retry policy, contact resolver, setting checker
|   |   `-- Templates/                TemplateRenderer, EmailRenderer, PlainTextRenderer
|   |-- Abstractions/                  Database, sender, publisher, rule, renderer and push ports
|   `-- DependencyInjection.cs        AddApplicationServices
|-- Notification.Infrastructure/
|   |-- DependencyInjection.cs        AddInfrastructureServices
|   |-- Messaging/                    Consumers, DeliveryPublisher, NotificationEndpoints,
|   |                                 WorkerOptions
|   |-- Persistence/                  NotificationDbContext, design-time factory,
|   |   |-- Configurations/           One EF configuration per entity
|   |   `-- Migrations/               Current pipeline and historical inbox migrations
|   |-- RateLimiting/                 RedisRateLimitStore
|   `-- Senders/                      InAppSender, EmailSender, SmsSender,
|                                     AndroidPushSender, SenderFactory
`-- Notification.API/
    |-- Controllers/                  InboxController, SettingsController, AndroidDeviceController
    |-- Hubs/NotificationHub.cs        Hub, user ID provider and SignalR inbox pusher
    `-- Program.cs                    API or worker host selected by configuration
```

| Boundary | Responsibility and source |
|---|---|
| Shared RabbitMQ setup | [BuildingBlocks Extension.cs](../../../BuildingBlocks/BuildingBlocks.Messaging/MassTransit/Extension.cs): `AddMessageBroker` owns bus creation, host, credentials, and shared endpoint naming. |
| Infrastructure registration | [DependencyInjection.cs](../Notification.Infrastructure/DependencyInjection.cs): registers PostgreSQL, Redis, publishers, senders, and calls `AddMessageBroker`. |
| Notification endpoints | [NotificationEndpoints.cs](../Notification.Infrastructure/Messaging/NotificationEndpoints.cs): declares consumers, ingress/delivery queues, EF Outbox, retry, prefetch, and concurrency. |
| Application registration | [DependencyInjection.cs](../Notification.Application/DependencyInjection.cs): registers handlers, rules in execution order, renderers, and `TimeProvider`. |
| Host composition | [Program.cs](../Notification.API/Program.cs): calls both registration methods and selects API or worker hosting. |

## 2. End-to-end flow

```text
Order / Auth / Marketing producer
  -> business transaction + producer Outbox
  -> producer relay -> RabbitMQ
       notification.critical | notification.batch
  -> NotificationRequestedConsumer.Consume
  -> AcceptNotificationHandler.HandleAsync
       validate -> lock/deduplicate -> evaluate each catalog channel
       -> commit notification + deliveries + outgoing Outbox commands
  -> MassTransit Outbox relay
       -> SendDelivery(DeliveryId), sent directly to the selected queue
          |-- send.inapp
          |-- send.email.{critical|batch}
          |-- send.sms.{critical|batch}
          `-- send.push.{critical|batch}
  -> SendDeliveryConsumer.Consume
  -> SendDeliveryHandler.HandleAsync
       lock delivery -> read status -> save attempt -> recheck permission
       -> SenderFactory.For(channel) -> sender -> save result
```

```mermaid
sequenceDiagram
    participant O as Order and Order DB
    participant Q as RabbitMQ
    participant A as NotificationRequestedConsumer and handler
    participant D as Notification DB
    participant R as MassTransit Outbox relay
    participant W as SendDeliveryConsumer and handler
    participant P as Selected sender
    O->>O: Commit order and outgoing notification request
    O->>Q: Relay NotificationRequested to notification.critical
    Q->>A: Consume request
    A->>A: Validate, deduplicate and evaluate all catalog channels
    A->>D: Commit notification, deliveries and outgoing commands
    A-->>Q: ACK after consumer Outbox transaction completes
    R->>D: Read committed outgoing messages
    R->>Q: SendDelivery for each Queued delivery
    Q->>W: Consume command from the selected channel queue
    W->>D: Lock delivery, read status and persist attempt
    W->>W: Recheck settings and Android registration
    W->>P: Send using saved recipient and content
    alt Success
        W->>D: Save Sent, SentAt and optional ProviderMessageId
        W-->>Q: ACK
    else Transient failure with attempts remaining
        W->>D: Save LastError and keep Queued
        W->>W: Throw to trigger endpoint retry
    else Permanent failure or exhausted attempts
        W->>D: Save Failed and LastError
        W-->>Q: ACK
    end
```

## 3. Producer and wire contracts

[OrderNotification.StageAsync](../../Ecommerce.Order/Order.Application/Commons/OrderNotification.cs) builds one `NotificationRequested` for the order. `NotificationId` is `order.Id`; the key is `order:{order.Id:D}:created`. Parameters are `orderNumber`, `total`, and `currency` (`VND`). The request goes to `notification.critical` through the Order EF bus Outbox.

| Contract | Fields and meaning |
|---|---|
| `NotificationRequested` | `NotificationId: Guid`; `TypeKey: string`; `UserId: Guid`; `DeduplicationKey: string`; `CorrelationId: string?`; `OccurredAtUtc: DateTimeOffset`; `Parameters: Dictionary<string, JsonElement>`. |
| `SendDelivery` | `DeliveryId: Guid`, identifying exactly one saved delivery. Recipient and content are loaded from the DB. |
| `VerifiedEmailChanged` / `VerifiedPhoneChanged` | `UserId: Guid`, `Address: string`, `VerifiedAt: DateTimeOffset`. Both are handled by `VerifiedContactConsumer` on `notification.contacts`. |

## 4. Acceptance handler and rule pipeline

Source: [AcceptNotificationHandler.cs](../Notification.Application/Features/Commands/AcceptNotification/AcceptNotificationHandler.cs).

| Execution order | Method or component | Actual behavior |
|---|---|---|
| 1 | `NotificationRequestValidator.ValidateAndGetDefinition` | Validates request structure and resolves the catalog entry. Structural rejection is logged and returned as `InvalidRequest`. |
| 2 | `PayloadHasher.Compute` and payload-size validation | Serializes parameters with top-level keys sorted using ordinal comparison, then hashes `TypeKey` and that serialized parameter string with SHA-256. Nested JSON values are not recursively canonicalized. |
| 3 | `BeginAcceptanceAsync`, `LockAcceptanceAsync` | Uses the existing consumer transaction, or opens an owned transaction when called outside it. PostgreSQL transaction advisory locks protect the notification ID and user/deduplication key. |
| 4 | `FindExistingResultAsync` | Matches notification ID or `(UserId, DeduplicationKey)`. Same business key and hash means `Duplicate`; conflicting payload, reused ID, or different matching rows means `Conflict`. |
| 5 | `BuildNotification` | Creates the shared notification record using catalog category/priority, serialized parameters, hash, and acceptance time. |
| 6 | `AddDeliveryAsync` for every catalog channel | Runs the pipeline, creates a delivery even when suppressed, and calls `DeliveryPublisher.StageAsync` only for `Queued` deliveries. |
| 7 | `SaveChangesAsync` and transaction completion | Saves notification, deliveries, and staged outgoing commands together. The handler commits only a transaction it owns; MassTransit completes its consumer transaction after the consumer returns. |

Validation limits currently include nonempty notification/user IDs; a valid occurrence time no more than five minutes in the future; a known type; a nonblank deduplication key of at most 200 characters without control characters; at most 32 parameters; parameter keys at most 128 characters; and serialized parameters at most 64 KiB in UTF-8.

`DeliveryRulePipeline.EvaluateAsync` creates a separate `DeliveryContext` for each channel:

| Rule, in DI order | Work performed | Rejection behavior |
|---|---|---|
| `SettingRule` | Calls `SettingChecker`. Transactional and Security are allowed; Marketing requires an explicit opt-in for that channel. | `opted_out` |
| `ContactRule` | Resolves the recipient. InApp uses the user ID; Email/SMS use a primary verified contact; Android uses the primary registered installation ID. | Usually `no_verified_contact`; account-email types have additional checks. |
| `RateLimitRule` | Reserves one Redis quota entry per notification ID within the user/type window. | `rate_limited` |
| `RenderRule` | Calls `TemplateRenderer` to generate subject/body for the selected template and channel. | Invalid content/template errors propagate and roll back the entire acceptance transaction. |

A rule returning a reason stops only the current channel and produces `Suppressed`. The next channel is still evaluated. A thrown exception aborts acceptance instead of committing a partial notification.

`DeliveryContext` contains `Request`, `Definition`, `Channel`, mutable `Recipient`, and nullable `Content` (`Subject`, `Body`). The returned `DeliveryRuleResult` contains `SuppressionReason`, `Recipient`, and `Content`. There are no standalone `RuleResult` or `RenderedMessage` types in the implementation.

`Recipient`, `Subject`, and `Body` are saved snapshots. Retry does not resolve or render again. Duplicate acceptance does not rebuild deliveries after catalog changes.

### Acceptance results and broker behavior

| Result or error | Consumer behavior |
|---|---|
| `Accepted` | Returns normally; the incoming message is acknowledged after the consumer transaction completes. |
| `Duplicate` | Returns normally without creating more deliveries or outgoing commands. |
| `InvalidRequest` | Handler logs the reason; consumer throws `ArgumentException` to fault the message. |
| `Conflict` | Consumer logs the conflict and throws `NotificationConflictException`. The existing notification remains unchanged. |
| Database or Redis failure | Configured ingress retry handles DB/EF and Redis connection/timeout exceptions with 200 ms, 1 s, and 3 s delays. Exhausted faults go to the endpoint's `_error` queue. |
| Rendering or other unhandled failure | Propagates to MassTransit; exceptions outside the ingress retry filter fault without those transient retries. |

## 5. Catalog, contacts, templates, and quota

Source: [NotificationTypeCatalog.cs](../Notification.Application/Commons/NotificationTypeCatalog.cs).

| TypeKey | Category | Priority | Channels | TemplateKey |
|---|---|---|---|---|
| `order.created` | Transactional | Critical | InApp, Email, Sms, AndroidPush | `order-confirmation` |
| `auth.registration-confirmation` | Security | Critical | Email | `registration-confirmation` |
| `auth.password-reset` | Security | Critical | Email | `password-reset` |
| `marketing.promo-code` | Marketing | Batch | Email, AndroidPush | `promo-code` |
| `marketing.campaign` | Marketing | Batch | Email, AndroidPush, InApp | `campaign` |
| `marketing.sms-promo` | Marketing | Batch | Sms | `sms-promo` |

`NotificationTypeDefinition` contains `TypeKey`, `Category`, `Priority`, `Channels`, and `TemplateKey`; `QueueName` derives the ingress queue from priority.

Auth synchronizes primary verified Email/SMS contacts; newer verification data wins. Phone events require E.164. Registration confirmation may use the pending expectedEmail supplied by Auth; password reset must match the current verified expectedEmail.

Android installationId is stored in UserContact.Address. Only one primary contact is selected per user/channel, and an Android address cannot belong to two users. Sending rechecks registration; expired-registration cleanup uses a timestamp guard to preserve newer registrations.

TemplateRenderer selects an active template using Parameters.language, falling back to vi. Placeholders {{parameterName}} accept strings/numbers. Email body parameters are HTML-encoded; plain-text values are preserved. Subject must be nonblank, <=200 characters, without controls. Body rejects NUL; SMS is limited to 480 characters. Account links require absolute HTTP/HTTPS URLs.

Redis quota defaults are Security 10/hour, Transactional 30/hour, and Marketing 2/day, per user/type. The same notification ID reserves one slot across its channels and retries. Redis reservations are outside the PostgreSQL transaction and can remain until expiry after a DB rollback. A configured limit of zero or less bypasses quota for that category.

## 6. Delivery worker, sender selection, and retry

Source: [SendDeliveryHandler.cs](../Notification.Application/Features/Commands/SendDelivery/SendDeliveryHandler.cs).

1. `SendDeliveryConsumer` passes `context.Message.DeliveryId` to the handler.
2. `LockDeliveryAsync` acquires a PostgreSQL session advisory lock and holds the connection until the attempt ends. A concurrent command for the same delivery waits for the lock. The lock is released on disposal; a disconnected session also loses its lock.
3. Load the row after acquiring the lock. Missing or non-`Queued` rows return immediately. A queued row whose attempt budget is already exhausted is marked `Failed`.
4. Load the notification owner/category. Increment `Attempts`, set `LastAttemptAt`, and save before provider I/O.
5. Recheck settings and, for Android, the saved recipient's registration. Revocation produces `Suppressed`.
6. Create a linked 20-second timeout. `SenderFactory.For(Channel)` returns `LoggingSender(CircuitBreakerSender(sender))` and invokes it with the saved delivery.
7. Save `Sent`, `SentAt`, and the optional provider reference on success. Clear `LastError`.

The session lock spans the send without an explicit DB write transaction across provider I/O. `Attempts` counts processing attempts, including permission rejection or an open circuit, rather than exact provider calls.

| Sender | Work and duplicate handling |
|---|---|
| `InAppSender` | Inserts into `inbox_messages` with conflict protection on user/notification, reads the saved row, and attempts SignalR delivery. SignalR failure does not discard the inbox message. |
| `EmailSender` | Sends HTML over SMTP with SSL and a Message-ID derived from the delivery ID. SMTP exposes no provider reference; this header does not guarantee deduplication. |
| `SmsSender` | Sends HTTPS JSON `{to, text}` with `Idempotency-Key = DeliveryId`. A bearer token is optional; provider reference comes from `X-Message-Id` when present. Deduplication requires provider support. |
| `AndroidPushSender` | Uses Firebase with the stored installation ID, subject/body, and notification ID. Revoked/expired registrations are suppressed; specific permanent provider rejections fail immediately. |

| Outcome | Saved state | Retry / acknowledgement |
|---|---|---|
| Success | `Sent`, timestamp and optional provider ID | Return normally; ACK. |
| Permission/registration revoked | `Suppressed`, reason in `LastError` | Return normally; ACK. |
| Permanent provider/configuration error | `Failed`, reason in `LastError` | Return normally; ACK. |
| Transient error with budget remaining | Keep `Queued`; save exception type in `LastError` | Throw to trigger the endpoint retry policy. |
| Transient error on final attempt | `Failed`, `LastError` | Return normally; ACK. No automatic `_error` message is created for this handled failure. |
| Host cancellation or unhandled persistence failure | Depends on the last successful DB save | Propagates; broker delivery can be retried/redelivered. |

`NotificationRetryPolicy.MaxAttempts` is four: the first attempt plus three retries. Critical delivery endpoints wait 2/4/8 seconds. External-channel Batch endpoints wait 30/120/600 seconds. InApp uses one shared endpoint configured with the Critical schedule for both priorities. `UseMessageRetry` keeps a concurrency slot occupied during its delays.

Circuit-breaker defaults are three handled failures and a 30-second open period. Policies are shared per channel inside one process; different replicas have independent policies. Permanent errors, suppression, and cancellation are excluded. An open Email circuit does not open the SMS circuit.

A provider can accept a send before a crash prevents saving Sent. Redelivery may then send again. Locks/status checks reduce duplicates; only inbox uniqueness or supported provider idempotency adds stronger protection. Sent means provider acceptance, not user receipt/read.

## 7. Runtime roles, endpoints, and capacity

`Program.cs` registers Application and Infrastructure for both host types. API hosts HTTP/SignalR and migrates the historical inbox before the pipeline schema. Worker uses a generic host. Roles may be api, worker, or api,worker; worker requires external Worker:Channels. InApp belongs to API.

| Role / endpoint group | Queues | Default concurrency / prefetch |
|---|---|---|
| API ingress | `notification.critical`, `notification.batch` | No explicit per-endpoint limit set here. |
| API contact synchronization | `notification.contacts` | No explicit per-endpoint limit set here. |
| API InApp | `send.inapp` | 4 / 4 |
| Worker, selected external channels, Critical | `send.email.critical`, `send.sms.critical`, `send.push.critical` | 16 / 16 per selected endpoint |
| Worker, selected external channels, Batch | Corresponding `.batch` queues | 2 / 4 per selected endpoint; 20 messages/second by default |

Compose defaults to two Notification processes: API has four receive endpoints; outbound worker has six. Ten endpoints do not mean ten OS processes. Tye combines roles locally. Replicas compete on shared queues; capacity and Batch limits apply per endpoint/process, not globally.

## 8. Data dictionary and constraints

Enums are stored as strings. Pipeline `DateTimeOffset` fields use UTC PostgreSQL timestamps with time zone. The historical inbox retains string user IDs and timestamps without time zone.

| Entity / table | Fields |
|---|---|
| `Notification` / `notifications` | `id: uuid` (producer notification ID, PK); `user_id: uuid`; `type_key: text`; `category: text`; `priority: text`; `deduplication_key: text`; `payload_hash: text`; `parameters: jsonb`; `created_at: timestamptz` (acceptance time). |
| `NotificationDelivery` / `notification_deliveries` | `id: uuid` (PK); `notification_id: uuid` (FK); `channel: text`; `priority: text`; nullable `recipient`, `subject`, `body`; `status: text`; `attempts: integer` (default 0); nullable `last_attempt_at: timestamptz`, `provider_message_id: text`, `last_error: text`; `created_at: timestamptz`; nullable `sent_at: timestamptz`. |
| `InboxMessage` / `inbox_messages` | `id: integer` (legacy generated PK); `user_id: string` (max 64); nullable `notification_id: uuid`; `title: string` (max 200); `body: text`; `is_read: boolean`; nullable `read_at`, `created_at` as timestamps without time zone. Legacy column `type` is written by InApp SQL but is not an entity property. |
| `UserContact` / `user_contacts` | `id: uuid` (PK); `user_id: uuid`; `channel: text`; `address: text`; nullable `verified_at: timestamptz`; `created_at: timestamptz` (DB default `now()`); `is_primary: boolean`. Android uses `verified_at` as the registration timestamp. |
| `NotificationSetting` / `notification_settings` | Composite PK `(user_id: uuid, category: text, channel: text)`; `opt_in: boolean` (default false); `updated_at: timestamptz`. Only Marketing rows and defined channel names are accepted by DB checks. There is no separate ID column. |
| `NotificationTemplate` / `notification_templates` | `id: uuid` (PK); `template_key: text`; `channel: text`; `language: text`; `version: integer`; `subject: text`; `body: text`; `is_active: boolean`. |

| Table | Unique / integrity constraints |
|---|---|
| `notifications` | Unique `(user_id, deduplication_key)` in addition to the ID primary key. |
| `notification_deliveries` | Unique `(notification_id, channel)` and FK to `notifications`. |
| `inbox_messages` | Unique `(user_id, notification_id)`; legacy rows may have a null notification ID. The current EF configuration does not declare a notification FK. |
| `user_contacts` | Unique `(user_id, channel, address)`; partial unique `(user_id, channel)` where primary; partial unique Android `address` named `ux_android_fid`. |
| `notification_templates` | Unique `(template_key, channel, language, version)`; partial unique `(template_key, channel, language)` where active. |

The inbox is mapped with `ExcludeFromMigrations` in the pipeline context. Historical migrations and `Notification.Data.ApplicationDbContext` are retained for upgrading existing data; pipeline migration history uses `__NotificationPipelineMigrations`. These histories are not redundant files to delete during cleanup. MassTransit also owns its Inbox/Outbox technical tables.

## 9. HTTP API

Controllers require authentication and the `ApiScope` policy. Ownership comes from `ICurrentUser`, not a user ID supplied in the request body.

| Endpoint | Handler and behavior |
|---|---|
| `GET /api/v1/notification/inbox?pageNumber=1&pageSize=20` | `ListInboxHandler`: current user's items, total count, and unread count. Page number 1..1,000,000; size 1..100. |
| `PUT /api/v1/notification/inbox/{id}/read` | `MarkReadHandler`: mark an owned item read; 204 on success/already read, 404 if not found for that user. |
| `PUT /api/v1/notification/inbox/read-all` | `MarkReadHandler`: mark the user's unread items; preserve existing read timestamps. |
| `GET /api/v1/notification/settings` | `GetSettingsHandler`: Marketing preference for each channel; missing rows return `OptIn=false`. |
| `PUT /api/v1/notification/settings/Marketing/{channel}` | `UpdateSettingHandler`, JSON `{ "optIn": true }`; invalid category/channel or missing value returns 400. |
| `PUT /api/v1/notification/android-device` | `AndroidDeviceRegistration.RegisterAsync`, JSON `{ "installationId": "..." }`; 204 or 409 when another user owns the installation. |
| `DELETE /api/v1/notification/android-device` | `AndroidDeviceRegistration.UnregisterAsync`, same JSON body; removes the current user's matching registration. |

Installation IDs allow 1..256 ASCII letters, digits, hyphens, and underscores. SignalR uses `/hubs/notification`; persisted inbox access remains available when push fails. No SignalR backplane is configured.

## 10. Patterns and implementation boundaries

| Pattern | Implementation |
|---|---|
| Registry | `Commons/NotificationTypeCatalog.cs` maps a type to category, priority, channels, and template. |
| Sender Strategy and Factory | `INotificationSender` and `ISenderFactory` are in `Abstractions/INotificationSender.cs`; the factory builds a channel dictionary from DI. |
| Rule pipeline | `IDeliveryRule` and ordered rules under `Features/Commands/AcceptNotification/Rules`. A returned reason suppresses one channel. |
| Renderer Strategy | `IChannelRenderer.FormatBodyParameter` and `MaximumBodyLength` customize body substitution; `TemplateRenderer` performs template lookup and rendering. |
| Decorator | Logging wraps circuit breaking, which wraps the selected sender. The supporting classes are colocated in `Senders/SenderFactory.cs`. |
| Transactional Outbox / idempotent consumption | Producer Outbox, Notification EF consumer/bus Outbox, business deduplication keys, and delivery/inbox unique constraints. |

MassTransit uses RabbitMQ consumers, not its separate in-process Mediator. Delivery scheduling uses broker retries and Outbox forwarding.

## 11. Configuration

Environment variables use `__` in place of configuration `:` separators.

| Configuration | Purpose / default |
|---|---|
| `ConnectionStrings__DefaultConnection` | PostgreSQL connection used by Notification. |
| `MessageBroker__Host`, `__UserName`, `__Password` | Read by the shared BuildingBlocks RabbitMQ setup. |
| `Roles`, `Worker__Channels` | API/worker selection; example outbound channels: `Email,Sms,AndroidPush`. |
| `EmailSetting__Email`, `__Password`, `__Host`, `__Port`, `__DisplayName` | SMTP settings; port defaults to 587 and display name to Ecommerce. |
| `Delivery__Redis` | Redis connection string for quota. |
| `NotificationRateLimit__{Category}__Limit`, `__WindowSeconds` | Override the per-user/type quota. |
| `Delivery__Sms__Endpoint`, `__Token` | HTTPS SMS provider URL and optional bearer token. |
| `Delivery__Firebase__ProjectId`, `GOOGLE_APPLICATION_CREDENTIALS` | Firebase project and Application Default Credentials. |
| `Delivery__Concurrency__{Channel}` or `__{Channel}__{Priority}` | Per-endpoint concurrency; more specific value takes precedence; clamped to 1..128. |
| `Delivery__Prefetch__{Channel}__{Priority}` | Prefetch override, clamped to 1..256. |
| `Delivery__BatchPerSecond__{Channel}` | Per-process Batch endpoint limit; default 20. |
| `Delivery__CircuitBreaker__FailureThreshold`, `__BreakSeconds` | Defaults 3 and 30. |
| `Telemetry__Prometheus` | Exposes `/metrics` when enabled. Sender metrics include calls and duration by channel/outcome. |

Sender logs include delivery ID, channel, attempt, outcome, and elapsed time. Application logging should not add recipients, device identifiers, message bodies, or account links. Sender metrics cover calls entering the wrapper, including circuit rejection; they are not a complete count of all suppressed acceptance/delivery decisions.

## 12. Phases and verification status

1. [Phase 1 - Order delivery foundation](phases/01-order-inapp-email.md): historical InApp/Email MVP boundary and its stages.
2. [Phase 2 - Policy, four channels, and rollout](phases/02-policy-channels-rollout.md): current policy, SMS/Android, workload isolation, and operational checks.

Local checks passed build, PostgreSQL/Redis acceptance, contact synchronization, Android registration/removal, four-channel routing, suppression, deduplication, InApp replay, settings, endpoint configuration, and circuit isolation. Contacts used in-memory MassTransit; endpoint probes did not start RabbitMQ. Real SMTP/SMS/Firebase sends and real-broker Outbox recovery still require rollout validation.
