using EcoHarmonogramApiClient;
using EcoHarmonogramCalendar.Api.Infrastructure;
using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;
using EcoHarmonogramCalendar.Api.Modules.Calendar;
using EcoHarmonogramCalendar.Api.Modules.Lookup;
using EcoHarmonogramCalendar.Api.Security;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddEcoHarmonogramApiClient();
builder.Services.AddTransient<ApiKeyEndpointFilter>();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCalendarModule(builder.Configuration);
builder.Services.AddLookupModule(builder.Configuration);
builder.AddObservability(); // last: wraps every logging provider with apiKey redaction

var app = builder.Build();

app.UseObservability();

// The URL builder (UrlBuilder:Enabled, default on): the page (wwwroot/index.html) at /, public, it holds nothing
// secret; its /lookup/* endpoints need the key. Off: neither exists, the calendar is unaffected.
var urlBuilderEnabled = app.Services.GetRequiredService<IOptions<UrlBuilderSettings>>().Value.Enabled;
if (urlBuilderEnabled)
{
    app.UseDefaultFiles();
    app.UseStaticFiles(new StaticFileOptions
    {
        OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = LookupModule.PageCacheControl,
    });
}

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

//app.UseHttpsRedirection();
app.MapHealthEndpoints();
app.MapCalendarModule();
if (urlBuilderEnabled)
    app.MapLookupModule();

app.Logger.LogInformation("EcoHarmonogramCalendar.Api v{Version} starting", AppVersion.Current);

app.Run();

/// <summary>Visible to <c>WebApplicationFactory&lt;Program&gt;</c> in the integration tests.</summary>
public partial class Program;
