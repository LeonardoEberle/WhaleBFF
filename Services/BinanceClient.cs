using System.Net.Http.Json;

namespace Whale.BFF.Services;

public class BinanceClient
{
    private readonly HttpClient _http;

    public BinanceClient(HttpClient http)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromMilliseconds(1500);
    }

    private sealed class TickerPrice
    {
        public string symbol { get; set; } = string.Empty;
        public string price { get; set; } = "0";
    }

    public async Task<(decimal price, bool ok)> GetPriceAsync(string symbol, CancellationToken ct)
    {
        // Simple retry (2 tentativas) com pequeno atraso
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var resp = await _http.GetAsync($"/api/v3/ticker/price?symbol={Uri.EscapeDataString(symbol)}", ct);
                if (!resp.IsSuccessStatusCode)
                {
                    await Task.Delay(150 * (attempt + 1), ct);
                    continue;
                }
                var json = await resp.Content.ReadFromJsonAsync<TickerPrice>(cancellationToken: ct);
                if (json == null || string.IsNullOrWhiteSpace(json.price))
                    return (0m, false);
                if (decimal.TryParse(json.price, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var price))
                    return (price, true);
                return (0m, false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                await Task.Delay(150 * (attempt + 1), ct);
                continue;
            }
        }
        return (0m, false);
    }
}