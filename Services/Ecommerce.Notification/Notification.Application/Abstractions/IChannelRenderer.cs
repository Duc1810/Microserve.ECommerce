using Notification.Domain.Enums;
using Notification.Contracts;

namespace Notification.Application.Abstractions;

public interface IChannelRenderer
{
    Channel Channel { get; }
    string FormatBodyParameter(string value);
    int? MaximumBodyLength { get; }
}
