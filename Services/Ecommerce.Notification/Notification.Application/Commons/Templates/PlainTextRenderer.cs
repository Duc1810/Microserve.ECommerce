using Notification.Application.Abstractions;
using Notification.Domain.Enums;

namespace Notification.Application.Commons.Templates;

public sealed class PlainTextRenderer(Channel channel, int? maximumBodyLength = null) : IChannelRenderer
{
    public Channel Channel => channel;
    public string FormatBodyParameter(string value) => value;
    public int? MaximumBodyLength => maximumBodyLength;
}
