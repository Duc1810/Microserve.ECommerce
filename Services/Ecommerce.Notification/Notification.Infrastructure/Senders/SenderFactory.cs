using System.Diagnostics.Metrics;
using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Notification.Application.Abstractions;
using Notification.Domain.Entities;
using Notification.Domain.Enums;
using Polly.CircuitBreaker;
using Polly;

namespace Notification.Infrastructure.Senders;

internal sealed class SenderFactory(IEnumerable<INotificationSender> senders, ChannelCircuitBreakers circuitBreakers,
    ILogger<LoggingSender> logger) : ISenderFactory
{
    // Log the outcome even when the breaker rejects an attempt before the provider call.
    private readonly IReadOnlyDictionary<Channel, INotificationSender> _sendersByChannel = senders.ToDictionary(
        sender => sender.Channel,
        sender => (INotificationSender)new LoggingSender(new CircuitBreakerSender(sender, circuitBreakers), logger));

    public INotificationSender For(Channel channel) => _sendersByChannel.TryGetValue(channel, out var sender)
        ? sender : throw new NotSupportedException($"No notification sender for {channel}.");
}

internal sealed class ChannelCircuitBreakers(IConfiguration configuration)
{
    private readonly IReadOnlyDictionary<Channel, IAsyncPolicy> _policiesByChannel = Enum.GetValues<Channel>()
        .ToDictionary(channel => channel, _ => (IAsyncPolicy)Policy
            .Handle<Exception>(exception => exception is not (PermanentDeliveryException or DeliverySuppressedException or OperationCanceledException))
            .CircuitBreakerAsync(
                Math.Max(1, configuration.GetValue("Delivery:CircuitBreaker:FailureThreshold", 3)),
                TimeSpan.FromSeconds(Math.Max(1, configuration.GetValue("Delivery:CircuitBreaker:BreakSeconds", 30)))));
    public IAsyncPolicy For(Channel channel) => _policiesByChannel[channel];
}

internal sealed class CircuitBreakerSender(INotificationSender inner, ChannelCircuitBreakers circuitBreakers) : INotificationSender
{
    public Channel Channel => inner.Channel;
    public Task<string?> SendAsync(NotificationDelivery delivery, CancellationToken cancellationToken) =>
        circuitBreakers.For(Channel).ExecuteAsync(token => inner.SendAsync(delivery, token), cancellationToken);
}

internal sealed class LoggingSender(INotificationSender inner, ILogger<LoggingSender> logger) : INotificationSender
{
    private static readonly Meter Meter = new("Notification.Delivery");
    private static readonly Counter<long> Calls = Meter.CreateCounter<long>("notification.sender.calls");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("notification.sender.duration", "ms");
    public Channel Channel => inner.Channel;

    public async Task<string?> SendAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        var outcome = "sent";
        try
        {
            return await inner.SendAsync(delivery, cancellationToken);
        }
        catch (Exception error)
        {
            outcome = error switch
            {
                BrokenCircuitException => "circuit_open",
                DeliverySuppressedException => "suppressed",
                OperationCanceledException => "canceled",
                _ => "failed"
            };
            throw;
        }
        finally
        {
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var tags = new TagList { { "channel", Channel.ToString() }, { "outcome", outcome } };
            Calls.Add(1, tags);
            Duration.Record(elapsed, tags);
            logger.LogInformation("Notification delivery {DeliveryId} channel {Channel} attempt {Attempt} outcome {Outcome} in {ElapsedMs} ms",
                delivery.Id, Channel, delivery.Attempts, outcome, elapsed);
        }
    }
}
