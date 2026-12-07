# E-commerce Microservices Platform

Hệ thống e-commerce theo kiến trúc microservices, viết bằng **.NET 8**, dùng **Clean Architecture** (API / Application / Domain / Infrastructure) cho từng service, **Ocelot** làm API Gateway, **Consul** cho service discovery, **RabbitMQ + MassTransit** cho event-driven/saga, và một dàn observability (OpenTelemetry/Jaeger, Serilog/Seq, Prometheus/Grafana).

> Tài liệu này được viết lại để khớp với trạng thái **thật** của code/docker-compose tại thời điểm cập nhật, thay cho bản README trước vốn mô tả nhiều thứ ở mức kỳ vọng/kế hoạch (.NET 10, React frontend, K8s/Helm...) chưa có trong repo.

---

## 1. Kiến trúc tổng quan

```mermaid
flowchart TB
    Client["Client"] --> GW["API Gateway (Ocelot)\nGateways/APIGateway"]

    GW --> AuthAPI["Authentication.API\n(JWT issuer, JWKS)"]
    GW --> ProductAPI["Production.API\n(Product catalog)"]
    GW --> CartAPI["Cart.API"]
    GW --> OrderAPI["Order.API\n(Saga orchestrator)"]

    CartAPI -- gRPC --> ProductAPI
    CartAPI -- "HTTP (resilient)" --> OrderAPI
    OrderAPI -- "HTTP (resilient)" --> CartAPI
    OrderAPI -- "HTTP (resilient)" --> ProductAPI
    OrderAPI -- "HTTP (resilient)" --> PaymentSvc["PaymentService\n(chưa có trong docker-compose)"]

    AuthAPI -- "publish user.created" --> MQ[("RabbitMQ\n+ MassTransit")]
    OrderAPI -- "saga events/commands" --> MQ
    MQ --> EmailAPI["Email.API"]
    MQ --> NotificationAPI["Notification.API"]

    AuthAPI --> AuthDB[("authdb\nPostgreSQL")]
    OrderAPI --> OrderDB[("orderdb\nPostgreSQL")]
    ProductAPI --> BasketDB[("basketdb\nPostgreSQL")]
    CartAPI --> BasketDB
    EmailAPI --> BasketDB
    NotificationAPI --> BasketDB

    ProductAPI --> Redis[("Redis")]
    ProductAPI --> ES[("Elasticsearch")]
    ProductAPI --> Ollama[("Ollama\nnomic-embed-text")]
    CartAPI --> Redis

    AuthAPI --> Consul[("Consul")]
    ProductAPI --> Consul
    GW --> Consul

    subgraph Observability
      OTel["OpenTelemetry"] --> Jaeger[("Jaeger")]
      Serilog["Serilog"] --> Seq[("Seq")]
      Prom[("Prometheus")] --> Grafana[("Grafana")]
    end

    subgraph "Hạ tầng có sẵn, chưa tích hợp vào code"
      Kafka[("Kafka + Zookeeper")]
    end
```

**Đọc diagram này thế nào:**
- Đường nét liền (gọi service) là HTTP/gRPC đồng bộ, có resilience handler (retry/circuit breaker qua `Microsoft.Extensions.Http.Resilience`).
- Nhánh qua RabbitMQ là bất đồng bộ (MassTransit), dùng cho saga Order và các event dạng `user.created`.
- Khối "Hạ tầng có sẵn, chưa tích hợp" — Kafka/Zookeeper đã được khai báo trong `docker-compose.yml` nhưng **chưa có producer/consumer nào trong code** dùng tới (xem mục 5 — Kafka).

---

## 2. Danh sách service

| Service | Thư mục | Layering | DB | Có trong `docker-compose.yml`? |
| --- | --- | --- | --- | --- |
| **API Gateway** | `Gateways/APIGateway` | Ocelot | — | ✅ `apigateway` |
| **Authentication** | `Services/Ecommerce.Authentication` | API/Application/Domain/Infrastructure | `authdb` (riêng) | ✅ `authAPI` |
| **Production (Product Catalog)** | `Services/Ecommerce.Production` | API/Application/Domain/Infrastructure | `basketdb` (**share với Cart**) | ✅ `productAPI` |
| **Cart** | `Services/Ecommerce.Cart` | API/Application/Domain/Infrastructure | `basketdb` (**share với Production**) | ✅ `cartAPI` |
| **Order** | `Services/Ecommerce.Order` | API/Application/Domain/Infrastructure | `orderdb` (riêng) | ✅ `orderAPI` |
| **Email** | `Services/Ecommerce.Email` | API | `basketdb` (dùng tạm, chưa có DB riêng) | ✅ `emailAPI` |
| **Notification** | `Services/Ecommerce.Notification` | API/BLL/DAL/Data + Web | `basketdb` (dùng tạm, chưa có DB riêng) | ✅ `notificationAPI` |
| **Dashboard** | `Services/Ecommerce.Dashboard` | API/Application/Domain/Infrastructure | — | ❌ chưa container hóa |
| **Payment** | `Services/Ecommerce.Payment/PaymentService` | — | — | ❌ chưa container hóa |
| **WebClient** | `Services/Ecommerce.WebClient` | React/Razor (2 bản) | — | ❌ chưa container hóa |

> ⚠️ **Database chưa tách hoàn toàn**: `basketdb` hiện đang được **4 service** (Production, Cart, Email, Notification) cùng kết nối vào (xem `docker-compose.override.yml`). Đây là vi phạm nguyên tắc database-per-service — khả năng cao là do cấu hình tạm/copy-paste khi scaffold Email và Notification, chưa kịp tách DB riêng.

---

## 3. Giao tiếp giữa các service

- **Đồng bộ (HTTP/gRPC)**: Order gọi HTTP tới Cart/Product/Payment (có resilience handler); Cart gọi gRPC tới Product, gọi HTTP tới Order.
- **Bất đồng bộ (RabbitMQ + MassTransit)**: Authentication publish `user.created` → Email, Notification subscribe. Order dùng MassTransit State Machine (Saga) để điều phối luồng đặt hàng.
- **Entry point duy nhất**: mọi request từ client đi qua API Gateway (Ocelot), có JWT auth.
- **Service Discovery**: Consul — Production và API Gateway đăng ký/tra cứu qua Consul.

## 4. Pattern đã áp dụng (xác nhận trong code)

- **Clean Architecture** 4-layer, nhất quán ở Authentication, Production, Cart, Order, Dashboard.
- **CQRS** với MediatR + FluentValidation (rõ nhất ở Order.Application).
- **Saga** thật — `Order.Application/Sagas/OrderState.cs` + `OrderStateMachine.cs`, dùng MassTransit State Machine.
- **Service Discovery** — Consul.
- **API Gateway** — Ocelot (`Gateways/APIGateway/Routers/ocelot.json`).
- **Resilience** — `Microsoft.Extensions.Http.Resilience` (retry/circuit breaker) trên các HttpClient liên service.
- **Observability** — OpenTelemetry → Jaeger, Serilog → Seq, Prometheus + Grafana + Promtail.
- **Outbox**: chưa xác nhận là outbox tự viết tay — nhiều khả năng chỉ là outbox built-in đi kèm MassTransit/EF Core, cần kiểm tra thêm nếu muốn khẳng định.

## 5. Kafka — trạng thái hiện tại

`docker-compose.yml` đã khai báo `kafka` + `zookeeper` (image Confluent, cấu hình listener đầy đủ trong `docker-compose.override.yml`), nhưng **chưa có service nào trong `Services/` produce hoặc consume Kafka topic**. Nói cách khác: hạ tầng đã có sẵn, nhưng chưa được tích hợp vào code nghiệp vụ.

**Gợi ý nếu muốn đưa Kafka vào dùng thật:**
- Không thay thế RabbitMQ cho saga/command hiện tại (RabbitMQ + MassTransit đang làm tốt việc đó).
- Dùng Kafka cho các luồng dạng **stream dữ liệu / nhiều consumer đọc lại**, ví dụ: đẩy sự kiện Order/Product sang Dashboard để tính số liệu real-time, hoặc feed dữ liệu hành vi cho Elasticsearch/Ollama embedding.
- Việc tích hợp nằm ở tầng Infrastructure của từng service (producer khi ghi DB, consumer dạng BackgroundService), theo đúng layering Clean Architecture đang dùng.

## 6. Chạy hệ thống (Docker Compose)

```bash
# Build và chạy toàn bộ service đã container hóa
docker compose up --build -d

# Theo dõi log
docker compose logs -f

# Kiểm tra trạng thái container
docker compose ps
```

**Lưu ý cổng (từ `docker-compose.override.yml`):**

| Service | Cổng host | Chú ý |
| --- | --- | --- |
| API Gateway | `5255` → container `8080` | entry point duy nhất cho client |
| Production.API | `5247` → `8080`, `5246` → gRPC `7001` | |
| basketdb (Postgres) | `55433` → `5432` | shared bởi Production/Cart/Email/Notification |
| orderdb (Postgres) | `5434` → `5432` | |
| authdb (Postgres) | `5435` → `5432` | |
| RabbitMQ | `5672` (AMQP), `15672` (UI, guest/guest) | |
| Kafka | `29092` (external listener) | chưa dùng trong code |
| Redis | `6379` | |
| Elasticsearch | `9200` | |
| Kibana | `5601` | |
| Consul | `8500` | |
| Jaeger UI | `16686` | OTLP gRPC `4317`, HTTP `4318` |
| Seq | `5341` (UI), `5342` (ingestion) | |
| Prometheus | `9090` | |
| Grafana | `3000` (admin/admin) | |

Các service **cartAPI, orderAPI, emailAPI, notificationAPI, authAPI** không public port ra host (bị comment trong override file) — chỉ gọi được qua network nội bộ hoặc qua API Gateway.

## 7. Việc còn thiếu / cần làm tiếp

1. Tách `basketdb` thành DB riêng cho từng service (Production, Cart, Email, Notification) để đúng database-per-service.
2. Container hóa Payment, Dashboard, WebClient vào `docker-compose.yml` nếu muốn chạy full stack bằng một lệnh.
3. Xác nhận/làm rõ Outbox pattern (tự viết hay built-in MassTransit).
4. Quyết định có tích hợp Kafka thật hay bỏ khỏi `docker-compose.yml` nếu không dùng, tránh gây hiểu nhầm về kiến trúc.
