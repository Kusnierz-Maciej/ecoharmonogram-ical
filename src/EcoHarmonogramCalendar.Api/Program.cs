using EcoHarmonogramApiClient;
using EcoHarmonogramCalendar.Api.Infrastructure;
using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;
using EcoHarmonogramCalendar.Api.Modules.Calendar;
using EcoHarmonogramCalendar.Api.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddEcoHarmonogramApiClient();
builder.Services.AddTransient<ApiKeyEndpointFilter>();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCalendarModule(builder.Configuration);
builder.AddObservability(); // last: wraps every logging provider with apiKey redaction

var app = builder.Build();

app.UseObservability();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

//app.UseHttpsRedirection();
app.MapHealthEndpoints();
app.MapCalendarModule();

app.Logger.LogInformation("EcoHarmonogramCalendar.Api v{Version} starting", AppVersion.Current);

app.Run();

/// <summary>Visible to <c>WebApplicationFactory&lt;Program&gt;</c> in the integration tests.</summary>
public partial class Program;
