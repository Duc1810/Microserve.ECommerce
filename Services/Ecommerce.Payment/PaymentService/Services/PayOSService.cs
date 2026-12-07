using BuildingBlocks.Commands;
using BuildingBlocks.Repository;
using BuildingBlocks.Results;
using MassTransit;
using Microsoft.Extensions.Options;
using PaymentService.Service;
using PayOS;
using Microsoft.EntityFrameworkCore;
using PaymentService.Data;
using PayOS.Exceptions;
using PayOS.Models;
using PayOS.Models.V2.PaymentRequests;
using PayOS.Models.Webhooks;
using System.Net;

namespace PaymentService.Services;

public class PayOSService : IPayOSService
{
    private readonly PayOSClient _client;
    private readonly PaymentDbContext _db;
    private readonly ILogger<PayOSService> _logger;
    private readonly ITransactionService _transactionService;

    public PayOSService(
        IOptions<PayOSConfig> payOSConfig, 
        ILogger<PayOSService> logger, 
        ITransactionService transactionService, PaymentDbContext db)
    {
        var config = payOSConfig.Value;
        _logger = logger;
        _client = new PayOSClient(config.ClientId, config.ApiKey, config.ChecksumKey);
        _transactionService = transactionService;
        _db = db;
    }

    public async Task<string> CreatePaymentLinkAsync(long orderCode, decimal amount, string description, string returnUrl, string cancelUrl, CancellationToken token = default)
    {
        int intAmount = decimal.ToInt32(amount);
        long expiredAt = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds();

        try
        {
            var paymentRequest = new CreatePaymentLinkRequest
            {
                OrderCode = orderCode,
                Amount = intAmount,
                Description = description,
                ReturnUrl = returnUrl,
                CancelUrl = cancelUrl,
                ExpiredAt = expiredAt,
            };

            var response = await _client.PaymentRequests.CreateAsync(paymentRequest, new RequestOptions<CreatePaymentLinkRequest> { MaxRetries = 0, TimeoutMs = 20000, CancellationToken = token });

            _logger.LogInformation("Successfully created payment link for OrderCode {OrderCode}", orderCode);

            if (response.OrderCode != orderCode || response.Amount != intAmount ||
                !Uri.TryCreate(response.CheckoutUrl, UriKind.Absolute, out var checkout) || checkout.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("Provider returned an invalid payment link");
            return response.CheckoutUrl;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating PayOS payment link for OrderCode {OrderCode}", orderCode);
            throw;
        }
    }

    public async Task<string?> FindPaymentLinkAsync(long orderCode, decimal amount, CancellationToken token)
    {
        try
        {
            var link = await _client.PaymentRequests.GetAsync(orderCode,
                new RequestOptions { MaxRetries = 0, TimeoutMs = 20000, CancellationToken = token });
            if (link.OrderCode != orderCode || link.Amount != amount || string.IsNullOrWhiteSpace(link.Id))
                throw new InvalidDataException("Provider returned a mismatched payment link");
            if (link.Status is PaymentLinkStatus.Cancelled or PaymentLinkStatus.Expired or PaymentLinkStatus.Failed)
                throw new PaymentLinkUnavailableException($"Provider confirmed payment link {link.Status}");
            return $"https://pay.payos.vn/web/{Uri.EscapeDataString(link.Id)}";
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    public async Task<Result<bool>> ProcessWebhookAsync(Webhook webhook)
    {
        WebhookData? webhookData = null;
        try
        {
            // 1. Verify webhook
            webhookData = await _client.Webhooks.VerifyAsync(webhook);

            _logger.LogInformation("Processing webhook for OrderCode {OrderCode}", webhookData.OrderCode);

            // Resolve the signed code, with GUID descriptions supported for legacy links.
            var ids = await _db.Database.SqlQuery<Guid>($"""
                SELECT order_id AS "Value" FROM payment_attempts WHERE order_code = {webhookData.OrderCode}
                """).ToListAsync();
            var orderId = ids.FirstOrDefault();
            if (ids.Count == 0 && !Guid.TryParse(webhookData.Description, out orderId))
            {
                _logger.LogWarning("Invalid OrderId in webhook description: {Description}", webhookData.Description);
                return Result<bool>.ResponseError("INVALID_ORDER_ID", "Description is not a valid Guid", HttpStatusCode.BadRequest);
            }

            // 3. Create account details
            var accountDetails = new AccountDetails(
                webhookData.AccountNumber,
                webhookData.CounterAccountName,
                webhookData.CounterAccountNumber,
                webhookData.CounterAccountBankName
            );

            // 4. Process payment using TransactionService with idempotent key
            var result = await _transactionService.ProcessPaymentAsync(
                orderId,
                webhookData.OrderCode,
                webhookData.Amount,
                webhookData.Reference,
                webhookData.Description,
                accountDetails
            );

            if (result.IsSuccess)
            {
                _logger.LogInformation("Successfully processed webhook for OrderId {OrderId}, TransactionId {TransactionId}",
                    orderId, result.Value?.Id);
                return Result<bool>.ResponseSuccess(true, "Webhook processed successfully");
            }
            else
            {
                _logger.LogWarning("Failed to process webhook for OrderId {OrderId}: {Error}",
                    orderId, result.Message);
                return Result<bool>.ResponseError(result.Error?.Code, result.Message, result.Error?.StatusCode ?? HttpStatusCode.InternalServerError);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing webhook for OrderCode {OrderCode}",
                webhookData?.OrderCode.ToString() ?? "Unknown");
            return Result<bool>.ResponseError("WEBHOOK_ERROR", ex.Message, HttpStatusCode.InternalServerError);
        }
    }
}

public class PayOSConfig
{
    public string ReturnUrl { get; set; } = string.Empty;
    public string CancelUrl { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ChecksumKey { get; set; } = string.Empty;
}
