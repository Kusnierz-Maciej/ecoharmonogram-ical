using EcoHarmonogramApiClient;
using EcoHarmonogramCalendar.Web.Modules.Calendar.Queries.GetEcoHarmonogramQuery;
using EcoHarmonogramCalendar.Web.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

// Api Client
builder.Services.AddEcoHarmonogramApiClient();

// Security
builder.Services.Configure<SecuritySettings>(builder.Configuration.GetSection("Security"));
builder.Services.AddTransient<ApiKeyEndpointFilter>();

// Queries
builder.Services.AddGetEcoHarmonogramQuery();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// Queries
app.MapGetEcoHarmonogramQuery()
    .AddEndpointFilter<ApiKeyEndpointFilter>();

app.Run();
