using Notification.Domain.Enums;
using System.Text.Encodings.Web;
using Notification.Application.Abstractions;
using Notification.Contracts;

namespace Notification.Application.Commons.Templates;

public sealed class EmailRenderer : IChannelRenderer
{
    public Channel Channel => Channel.Email;
    public string FormatBodyParameter(string value) => HtmlEncoder.Default.Encode(value);
    public int? MaximumBodyLength => null;
}
