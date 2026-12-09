using BuildingBlocks.EFCore;
using BuildingBlocks.Repository;
using Consul;
using Microsoft.EntityFrameworkCore;
using PaymentService.Data;
using PaymentService.Service;
using PaymentService.Services;
using PaymentService.Consumers;
using MassTransit;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Database Configuration
builder.Services.AddCustomDbContext<PaymentDbContext>(builder.Configuration);
builder.Services.AddScoped<DbContext>(provider => provider.GetRequiredService<PaymentDbContext>());

// Repository Pattern
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));

// Payment Services
builder.Services.AddScoped<ITransactionService, TransactionService>();
builder.Services.AddScoped<IPayOSService, PayOSService>();
builder.Services.AddHostedService<PaymentAttemptWorker>();

// PayOS Configuration
builder.Services.AddOptions<PayOSConfig>().BindConfiguration("PayOS")
    .Validate(c => IsHttpUrl(c.ReturnUrl) && IsHttpUrl(c.CancelUrl),
        "Configure absolute HTTP(S) URLs for PayOS:ReturnUrl and PayOS:CancelUrl")
    .ValidateOnStart();

// MassTransit Configuration
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<ProcessPaymentConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(builder.Configuration.GetConnectionString("RabbitMQ"));

        // Configure retry policy
        cfg.UseMessageRetry(r => r.Exponential(
            retryLimit: 5,
            minInterval: TimeSpan.FromSeconds(1),
            maxInterval: TimeSpan.FromMinutes(5),
            intervalDelta: TimeSpan.FromSeconds(2)));

        cfg.ConfigureEndpoints(context);
    });
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
    await dbContext.Database.EnsureCreatedAsync();
    await using var transaction = await dbContext.Database.BeginTransactionAsync();
    await using var schema = typeof(PaymentDbContext).Assembly.GetManifestResourceStream("PaymentService.PaymentAttempts.sql")!;
    using var reader = new StreamReader(schema);
    await dbContext.Database.ExecuteSqlRawAsync(await reader.ReadToEndAsync());
    await transaction.CommitAsync();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();

static bool IsHttpUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
    && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
