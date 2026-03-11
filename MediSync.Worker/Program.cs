// This entry point is for running the Worker as a standalone host.
// In the standard deployment, MediSync.Api hosts both the API and the TelemetryWorker.
var host = Host.CreateDefaultBuilder(args).Build();
await host.RunAsync();
