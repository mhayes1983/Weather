using System.Text.Json.Serialization;
using Weather.Core;
using Weather.Server;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddWeatherCore(builder.Configuration.GetSection(WeatherOptions.SectionName));
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseDefaultFiles();
app.MapStaticAssets();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseHttpsRedirection();
}

app.UseAuthorization();

// Before the controllers, so a refused request never reaches Weather Underground.
app.UseLookupLimits();

app.MapControllers();

app.MapFallbackToFile("/index.html");

app.Run();
