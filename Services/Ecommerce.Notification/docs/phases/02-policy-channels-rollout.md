# Phase 2 - Policy, Four Channels, and Rollout

Reviewed on 2026-12-09. This phase extends the historical [Phase 1 foundation](01-order-inapp-email.md) with Marketing preferences, quota, Batch isolation, SMS, Android Push, and operational visibility. The [main specification](../README.md) describes the current code and field definitions.

Current `order.created` selects InApp, Email, Sms, and AndroidPush. Every newly accepted order notification creates four delivery rows. Only eligible rows receive outgoing commands. Adding the SMS/Android templates does not backfill old notifications or automatically add deliveries to previously accepted events.

## Architecture

```mermaid
flowchart LR
    Producer[Order / Auth / Marketing producer] --> Ingress[notification.critical or notification.batch]
    Ingress --> Consumer[NotificationRequestedConsumer]
    Consumer --> Handler[AcceptNotificationHandler]
    Handler --> Rules[Setting then Contact then RateLimit then Render]
    Rules -->|Eligible| Commit[Notification and Queued delivery and EF Outbox]
    Rules -->|Rejected channel| Suppressed[Suppressed delivery with reason]
    Commit --> Relay[MassTransit Outbox relay]
    Relay --> Queues[Channel and priority queues]
    Queues --> Worker[SendDeliveryConsumer and handler]
    Worker --> Recheck[Recheck settings and Android registration]
    Recheck --> Factory[SenderFactory with logging and circuit breaker]
    Factory --> Senders[InApp / SMTP / SMS / Firebase]
```

Ingress, contact synchronization, and InApp run under the API role. Outbound Email/SMS/Android consumers run under the worker role, using the same image. RabbitMQ host/credential setup stays in BuildingBlocks; only Notification endpoint policy is local.

## Stage 2.1 - Policy, settings, quota, and rendering

| File / location | Input and result |
|---|---|
| `Notification.Application/Commons/NotificationTypeCatalog.cs` | TypeKey -> Category, Priority, Channels, TemplateKey. Catalog includes Order, account-security email, and Marketing types. |
| `Notification.Domain/Entities/NotificationSetting.cs` | Marketing-only preference keyed by UserId, Category, Channel; fields OptIn and UpdatedAt. |
| `Notification.Application/Features/Commands/UpdateSetting/` | Persist the authenticated user's Marketing opt-in. |
| `Notification.Application/Features/Queries/GetSettings/` | Return one Marketing preference per channel; absent rows are false. |
| `Notification.Application/Commons/SettingChecker.cs` | Allow Transactional/Security; require explicit Marketing opt-in. |
| `Notification.Application/Features/Commands/AcceptNotification/Rules/` | Execute SettingRule, ContactRule, RateLimitRule, RenderRule in that order. |
| `Notification.Infrastructure/RateLimiting/RedisRateLimitStore.cs` | Reserve one quota slot per NotificationId in the user/type window. |
| `Notification.Application/Commons/Templates/` | Select active template, validate placeholders/content, encode Email body parameters, and apply the SMS length limit. |

Execution example for `marketing.promo-code`:

```text
Producer sends NotificationRequested to notification.batch
  request.TypeKey = marketing.promo-code
  definition.Priority = Batch; Channels = [Email, AndroidPush]
  for each channel:
    SettingRule -> explicit Marketing OptIn?
    ContactRule -> saved recipient candidate
    RateLimitRule -> reserve quota using UserId + TypeKey + NotificationId
    RenderRule -> Subject and Body from template + parameters
    rejected -> Suppressed with LastError, no command
    eligible -> Queued snapshot + SendDelivery(DeliveryId) in EF Outbox
```

Default quotas per user/type are Security 10/hour, Transactional 30/hour, Marketing 2/day. One notification ID reserves one slot across channels/retries. Marketing is checked first. Redis reservations can survive DB rollback until expiry.

Stage exit checks: missing Marketing settings suppress delivery; explicit opt-in permits it when contact/quota/template checks pass; duplicate acceptance does not consume another quota entry; disabling opt-in after enqueue suppresses the delivery before the sender is called. Transactional/Security notifications remain outside the opt-out policy.

## Stage 2.2 - Four channels, contacts, and workload isolation

| Feature | Source and behavior |
|---|---|
| Four-channel order | Catalog selects all four channels. `20261209164100_AddOrderConfirmationSmsAndAndroidPushTemplates` adds the SMS and Android order-confirmation templates. |
| Verified Email/SMS | Auth emits contact events. `Messaging/VerifiedContactConsumer.cs` consumes both event types on `notification.contacts`; DbContext upserts only newer verified contact data. |
| Android registration | `AndroidDeviceController` -> `Features/Commands/ManageAndroidDevice/AndroidDeviceRegistration`. PUT registers a primary installation ID; DELETE removes the user's matching registration. |
| Worker routing | `Messaging/NotificationEndpoints.cs` registers channel/priority queues selected by WorkerOptions. |
| Sender selection | `Senders/SenderFactory.cs` applies the logging/circuit-breaker decorators and selects the concrete sender by Channel. |
| SMTP | `Senders/EmailSender.cs` sends directly through SMTP using EmailSetting; no transport wrapper is required. |
| SMS | `Senders/SmsSender.cs` posts HTTPS `{to, text}` with Idempotency-Key=DeliveryId. |
| Android | `Senders/AndroidPushSender.cs` calls Firebase; the delivery handler checks registration immediately before sending. |

### Current order example

| Delivery | Contact required | Queue if eligible |
|---|---|---|
| InApp | UserId | `send.inapp` |
| Email | Primary verified email | `send.email.critical` |
| Sms | Primary verified E.164 number | `send.sms.critical` |
| AndroidPush | Primary registered installation ID | `send.push.critical` |

A user with only Email and InApp eligibility still gets four rows: two Queued, two Suppressed/no_verified_contact. Only two commands enter the Outbox. A later contact registration does not automatically replay suppressed deliveries.

### Worker and priority behavior

Use API for ingress/contacts/InApp and worker for selected Email/Sms/AndroidPush channels. External Critical and Batch endpoints have independent slots. Defaults are 16/16 and 2/4 concurrency/prefetch; Batch limits are per process. InApp shares one queue. Delivery locking, permission rechecks, four-attempt budgets, retry delays, and per-channel circuit isolation follow the [worker specification](../README.md#6-delivery-worker-sender-selection-and-retry).

Stage exit checks: SMS retries reuse the same idempotency key; missing/removed Android registration prevents a Firebase call; terminal delivery replay does not send again; Batch traffic cannot consume the separate Critical endpoint's slots. External deduplication depends on provider support; SMTP retains its acknowledgement-loss duplicate window.

## Stage 2.3 - Deployment, verification, and operations

Use the [configuration reference](../README.md#11-configuration) for database, shared RabbitMQ, Redis, SMTP, SMS, Firebase, quota, endpoint capacity, and breaker settings. Compose uses separate API/worker processes; Tye combines them locally.

Settings: GET /api/v1/notification/settings; PUT /api/v1/notification/settings/Marketing/{channel} with {optIn:true}. Android: PUT/DELETE /api/v1/notification/android-device with {installationId:"..."}. Ownership comes from the token; conflicting Android registration returns 409.

See the [catalog](../README.md#5-catalog-contacts-templates-and-quota) for Auth/Marketing payload policies. Keep producer notification IDs and business keys stable.

### Rollout order

1. Back up the DB; drain old queues/pending email_deliveries and stop old workers before replacing the legacy pipeline.
2. Start API and apply historical inbox migrations before pipeline migrations; retain both histories.
3. Verify templates, constraints, contacts, endpoints, quota, and provider settings before switching producers.
4. Start outbound workers; verify InApp persistence and controlled SMTP/SMS/Firebase sends.
5. Reconcile Status, Attempts, LastAttemptAt, and LastError by channel; test throughput and restart recovery.

| Verification scenario | Required observation |
|---|---|
| Full-contact order | Four deliveries; four outgoing channel commands; independent outcomes. |
| No SMS/Android contact | Four rows, but no commands or provider calls for suppressed channels. |
| Marketing opt-out after enqueue | Delivery becomes Suppressed; sender is not called. |
| Android unregister after enqueue | Saved recipient fails the registration recheck; delivery becomes Suppressed. |
| Open Email circuit | Further Email provider calls stop while SMS still works. |
| Provider failure on all four attempts | Failed is persisted; handled exhaustion ACKs rather than automatically creating an `_error` message. |
| API/relay restart after acceptance commit | Committed outgoing commands eventually reach their queues. |
| Two workers processing the same delivery | Advisory locking serializes attempts; a terminal row is skipped. |

The [verification status](../README.md#12-phases-and-verification-status) distinguishes completed local checks from outstanding real-broker/provider validation. Complete the latter before production rollout.

There is no automatic replay API, operational channel switch, failure-alert workflow, or SignalR backplane in this implementation. A manual replay must consistently reset an exhausted attempt budget and stage a new SendDelivery command. Resetting Status alone cannot replay a delivery that has already used its budget. Multi-API real-time delivery needs backplane/routing work; persisted inbox access remains available.
