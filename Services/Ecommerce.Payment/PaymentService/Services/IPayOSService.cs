using BuildingBlocks.Results;
using PayOS.Models.Webhooks;

namespace PaymentService.Service;
public interface IPayOSService
{
    Task<string> CreatePaymentLinkAsync(long orderCode, decimal amount, string description, string returnUrl, string cancelUrl, CancellationToken token = default);
    Task<string?> FindPaymentLinkAsync(long orderCode, decimal amount, CancellationToken token);
    Task<Result<bool>> ProcessWebhookAsync(Webhook webhook);
}

public sealed class PaymentLinkUnavailableException(string reason) : Exception(reason);
