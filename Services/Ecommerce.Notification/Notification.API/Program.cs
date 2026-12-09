using BuildingBlocks.EFCore;
using BuildingBlocks.Identity;
using BuildingBlocks.Logging;
using BuildingBlocks.Observability.Authentication;
using BuildingBlocks.Observability.Exceptions.Handler;
using BuildingBlocks.Observability.Swagger;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.SignalR;
using Notification.API.Hubs;
using Notification.Application.Abstractions;
using Notification.Application;
using Notification.Data;
using Notification.Infrastructure.Messaging;
using Notification.Infrastructure.Persistence;
using Notification.Infrastructure;
using OpenTelemetry.Metrics;

// Outbound worker replicas only need the generic host for MassTransit.
var host = Host.CreateApplicationBuilder(args);
var roles = WorkerOptions.Parse(host.Configuration["Roles"], host.Configuration["Worker:Channels"]);
if (!roles.Api)
{
    host.Services.AddApplicationServices();
    host.Services.AddInfrastructureServices(host.Configuration, roles);
    await host.Build().RunAsync();
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddCustomSwagger();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<CustomExceptionHandler>();
builder.Services.AddJwtAuthWithManualJwks(builder.Configuration);
builder.Services.AddCurrentUser();
builder.Services.AddSignalR();
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
builder.Services.AddScoped<IInboxPusher, SignalRInboxPusher>();
builder.Services.AddCustomDbContext<ApplicationDbContext>(builder.Configuration);
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration, roles);
builder.Services.AddCors(options => options.AddPolicy("frontend7171", policy => policy
    .WithOrigins("https://localhost:7171").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
var metrics = builder.Configuration.GetValue<bool>("Telemetry:Prometheus");
if (metrics) builder.Services.AddOpenTelemetry().WithMetrics(m => m.AddMeter("Notification.Delivery").AddPrometheusExporter());
SerilogConfig.Configure(builder, "NotificationService");

var app = builder.Build();
// Upgrade the historical inbox schema before applying the notification pipeline migrations.
app.UseMigration<ApplicationDbContext>();
app.UseMigration<NotificationDbContext>();
app.UseCors("frontend7171");
app.UseHttpsRedirection();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseCustomSwagger(app.Services.GetRequiredService<IApiVersionDescriptionProvider>());
app.MapControllers();
if (metrics) app.MapPrometheusScrapingEndpoint();
app.MapHub<NotificationHub>("/hubs/notification");
await app.RunAsync();
