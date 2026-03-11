using System.Threading.Channels;
using Amazon;
using Amazon.DynamoDBv2;
using AWS.Logger;
using AWS.Logger.SeriLog;
using MediSync.Infrastructure.Models;
using MediSync.Infrastructure.Repositories;
using MediSync.Worker;
using MediSync.Worker.Handlers;
using MediSync.Worker.Services;
using Serilog;
using Serilog.Events;

// ── Early config read (needed before host is built) ───────────────────────────
var bootstrapConfig = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .AddEnvironmentVariables()
    .Build();

var awsRegion     = bootstrapConfig["AWS:Region"] ?? "eu-central-1";
var enableCloudWatch = bootstrapConfig.GetValue<bool>("Logging:EnableCloudWatch");
var logGroupName  = bootstrapConfig["Logging:CloudWatch:LogGroupName"] ?? "/medisync/api";
var useDynamoDB   = bootstrapConfig.GetValue<bool>("Storage:UseDynamoDB");

// ── Serilog configuration ─────────────────────────────────────────────────────
var loggerConfig = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties}{NewLine}{Exception}");

// CloudWatch sink — opt-in only. Disabled by default to avoid surprise charges.
// Enable via appsettings.json: Logging:EnableCloudWatch = true
// Requires valid AWS credentials (env vars, ~/.aws/credentials, or IAM role).
if (enableCloudWatch)
{
    loggerConfig.WriteTo.AWSSeriLog(
        new AWSLoggerConfig
        {
            LogGroup = logGroupName,
            Region   = awsRegion
        });
}

Log.Logger = loggerConfig.CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog();

    // ── Channel (Producer-Consumer backbone) ─────────────────────────────────
    builder.Services.AddSingleton(_ =>
        Channel.CreateBounded<PatientTelemetry>(new BoundedChannelOptions(10_000)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleWriter = false,
            SingleReader = false
        }));

    // ── Repository — toggle via appsettings.json Storage:UseDynamoDB ─────────
    if (useDynamoDB)
    {
        // Production: AWS DynamoDB (5 RCU/5 WCU — within permanent free tier)
        builder.Services.AddSingleton<IAmazonDynamoDB>(_ =>
            new AmazonDynamoDBClient(new AmazonDynamoDBConfig
            {
                RegionEndpoint = RegionEndpoint.GetBySystemName(awsRegion)
            }));

        builder.Services.AddSingleton<ISyncRepository, DynamoDbSyncRepository>();

        Log.Information("[STARTUP] Storage: DynamoDB | Region={Region} | Tables={Telemetry}/{Failed}",
            awsRegion,
            bootstrapConfig["AWS:DynamoDB:TelemetryTable"],
            bootstrapConfig["AWS:DynamoDB:FailedPacketsTable"]);
    }
    else
    {
        // Development: in-memory (no AWS required, no charges)
        builder.Services.AddSingleton<ISyncRepository, InMemorySyncRepository>();
        Log.Information("[STARTUP] Storage: InMemory (set Storage:UseDynamoDB=true for DynamoDB)");
    }

    // ── HttpClient with RandomFailureHandler (mock EHR) ─────────────────────
    builder.Services.AddTransient<RandomFailureHandler>();
    builder.Services.AddHttpClient("EhrClient", client =>
        {
            client.BaseAddress = new Uri("https://remote-ehr.ch");
            client.Timeout = TimeSpan.FromSeconds(10);
        })
        .AddHttpMessageHandler<RandomFailureHandler>();

    // ── EHR sync service (holds Polly singleton policies) ────────────────────
    builder.Services.AddSingleton<IEhrSyncService, EhrSyncService>();

    // ── Background worker (consumer of the channel) ───────────────────────────
    builder.Services.AddHostedService<TelemetryWorker>();

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    var app = builder.Build();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    // ── POST /telemetry ───────────────────────────────────────────────────────
    app.MapPost("/telemetry", async (
        PatientTelemetry telemetry,
        Channel<PatientTelemetry> channel,
        ILogger<Program> logger) =>
    {
        await channel.Writer.WriteAsync(telemetry);

        logger.LogInformation(
            "[API] Accepted | PatientId={PatientId} | HeartRate={HeartRate} | O2={OxygenLevel}",
            telemetry.PatientId, telemetry.HeartRate, telemetry.OxygenLevel);

        return Results.Accepted();
    })
    .WithName("PostTelemetry")
    .WithOpenApi();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
