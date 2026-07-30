using EcoHarmonogramApiClient;
using EcoHarmonogramCalendar.Api.Infrastructure;
using EcoHarmonogramCalendar.Api.Infrastructure.Logging;
using EcoHarmonogramCalendar.Api.Modules.Calendar;
using EcoHarmonogramCalendar.Api.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddEcoHarmonogramApiClient();
builder.Services.AddTransient<ApiKeyEndpointFilter>();
builder.Services.AddRequestLogging();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCalendarModule();

var app = builder.Build();

app.UseHttpLogging();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

//app.UseHttpsRedirection();
app.MapCalendarModule();

var version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "unknown";
app.Logger.LogInformation("EcoHarmonogramCalendar.Api v{Version} starting", version);

app.Run();
