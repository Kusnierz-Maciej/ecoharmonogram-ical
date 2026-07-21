using EcoHarmonogramCalendar.Web.Modules.Calendar.Queries.GetEcoHarmonogramQuery;
using EcoHarmonogramApiClient;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddEcoHarmonogramApiClient();

// Queries
builder.Services.AddGetEcoHarmonogramQuery();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// Queries
app.MapGetEcoHarmonogramQuery();

app.Run();
