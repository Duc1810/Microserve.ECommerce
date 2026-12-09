namespace Notification.Application.Abstractions;

public sealed class PermanentDeliveryException(string reason) : Exception(reason);
public sealed class DeliverySuppressedException(string reason) : Exception(reason);
