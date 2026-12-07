using BuildingBlocks.Messaging.Events;
using MassTransit;
using Notification.API.Email;
using RabbitMQ.Client;
using System.Net;

namespace Notification.API.Consumers
{
    public class UserCreatedEventConsumer(EmailQueue queue) : IConsumer<UserCreatedEvent>
    {
        public Task Consume(ConsumeContext<UserCreatedEvent> context)
        {
            var user = context.Message;
            var subject = string.IsNullOrWhiteSpace(user.Title) ? "🔐 Xác thực tài khoản" : user.Title;
            var link = WebUtility.HtmlEncode(user.Href);
            return queue.EnqueueAsync(EmailQueue.Key("verify", user.Email + "\n" + user.Token), new EmailRequestDTO
            {
                ToEmail = user.Email,
                Subject = subject,
                Body = $"""
                    <h2>{WebUtility.HtmlEncode(subject)}</h2>
                    <p>{WebUtility.HtmlEncode(user.Message ?? "Nhấn nút bên dưới để xác thực tài khoản của bạn.")}</p>
                    <p><a href="{link}">Xác thực email</a></p>
                    <p>Nếu nút không hoạt động, hãy sao chép liên kết sau vào trình duyệt:</p>
                    <p>{link}</p>
                    """
            }, context.CancellationToken);
        }
    }
    public sealed class UserCreatedEventConsumerDefinition
        : ConsumerDefinition<UserCreatedEventConsumer>
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<UserCreatedEventConsumerDefinition> _logger;

        public UserCreatedEventConsumerDefinition(
            IConfiguration configuration,
            ILogger<UserCreatedEventConsumerDefinition> logger)
        {
            _configuration = configuration;
            _logger = logger;

            Endpoint(e =>
            {
                e.Name = "email-user-created-direct-queue";
            });
        }

        protected override void ConfigureConsumer(
            IReceiveEndpointConfigurator endpointConfigurator,
            IConsumerConfigurator<UserCreatedEventConsumer> consumerConfigurator,
            IRegistrationContext context)
        {
            if (endpointConfigurator is IRabbitMqReceiveEndpointConfigurator rmq)
            {
                rmq.ConfigureConsumeTopology = false;

                var routingKey = _configuration["MessageBroker:RoutingKeys:UserCreated"];
                if (string.IsNullOrWhiteSpace(routingKey))
                    throw new InvalidOperationException(
                        "Missing config: MessageBroker:RoutingKeys:UserCreated");

                _logger.LogInformation(
                    "Binding direct for UserCreatedEvent with routingKey={Key}", routingKey);

                rmq.Bind("user-created", binding =>
                {
                    binding.ExchangeType = ExchangeType.Direct;
                    binding.RoutingKey = routingKey;
                });
            }
        }
    }
}
