using Microsoft.Extensions.Caching.Memory;
using Whale.BFF.Services;

var builder = WebApplication.CreateBuilder(args);

// CORS (ajuste AllowedOrigins em appsettings.json)
var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? new[] { "http://localhost:5174" };
builder.Services.AddCors(options =>
{
    options.AddPolicy("default", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddMemoryCache();

// HttpClient para Binance
var binanceBase = builder.Configuration.GetSection("Binance").GetValue<string>("BaseUrl") ?? "https://api.binance.com";
builder.Services.AddHttpClient<BinanceClient>(client =>
{
    client.BaseAddress = new Uri(binanceBase);
});

builder.Services.AddScoped<IMarketService, MarketService>();

var app = builder.Build();

app.UseCors("default");
app.MapGet("/api/market/quotes", async (string symbols, IMarketService market, HttpContext http, CancellationToken ct) =>
{
    var list = symbols.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                      .Select(s => s.ToUpperInvariant())
                      .Distinct()
                      .ToArray();
    if (list.Length == 0)
    {
        return Results.BadRequest(new { message = "Informe pelo menos um símbolo em 'symbols'" });
    }

    var (quotes, partial) = await market.GetQuotesAsync(list, ct);
    http.Response.Headers["Cache-Control"] = "public, max-age=5";
    return Results.Ok(new { quotes, partial, source = "binance", ttlSeconds = builder.Configuration.GetSection("Cache").GetValue<int>("TtlSeconds", 15) });
});

app.Run();