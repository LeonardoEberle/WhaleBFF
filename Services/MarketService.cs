using Microsoft.Extensions.Caching.Memory;
using Whale.BFF.Models;

namespace Whale.BFF.Services;

public interface IMarketService
{
    Task<(IReadOnlyList<QuoteDto> quotes, bool partial)> GetQuotesAsync(IEnumerable<string> symbols, CancellationToken ct);
}

internal sealed class MarketService : IMarketService
{
    private readonly IMemoryCache _cache;
    private readonly BinanceClient _binance;
    private readonly TimeSpan _ttl;

    private sealed record CacheItem(string Symbol, decimal Price, DateTimeOffset UpdatedAt, DateTimeOffset ExpiresAt);

    public MarketService(IMemoryCache cache, BinanceClient binance, IConfiguration cfg, IServiceProvider sp)
    {
        _cache = cache;
        _binance = binance;
        var ttlSeconds = cfg.GetSection("Cache").GetValue<int>("TtlSeconds", 15);
        _ttl = TimeSpan.FromSeconds(Math.Max(5, ttlSeconds));
    }

    public async Task<(IReadOnlyList<QuoteDto> quotes, bool partial)> GetQuotesAsync(IEnumerable<string> symbols, CancellationToken ct)
    {
        var list = new List<QuoteDto>();
        var partial = false;

        var tasks = symbols.Select(async s =>
        {
            var key = $"quote:{s.ToUpperInvariant()}";
            var now = DateTimeOffset.UtcNow;
            var stale = false;
            // Fallback: cache em memória
            if (_cache.TryGetValue<CacheItem>(key, out var item))
            {
                if (item.ExpiresAt > now)
                {
                    // válido
                    return new QuoteDto { Symbol = item.Symbol, Price = item.Price, UpdatedAt = item.UpdatedAt, Stale = false };
                }
                // expirado: marca como stale e tenta revalidar
                stale = true;
            }

            // Revalidação (stale-while-revalidate): retorna stale, mas tenta buscar em segundo plano
            var revalidateTask = _binance.GetPriceAsync(s, ct);
            try
            {
                var (price, ok) = await revalidateTask.ConfigureAwait(false);
                if (ok)
                {
                    var updated = new CacheItem(s.ToUpperInvariant(), price, now, now.Add(_ttl));
                    _cache.Set(key, updated, updated.ExpiresAt);
                    var dto = new QuoteDto { Symbol = updated.Symbol, Price = updated.Price, UpdatedAt = updated.UpdatedAt, Stale = false };
                    return dto;
                }
                else
                {
                    partial = true;
                    if (_cache.TryGetValue<CacheItem>(key, out var fallback))
                        return new QuoteDto { Symbol = fallback.Symbol, Price = fallback.Price, UpdatedAt = fallback.UpdatedAt, Stale = true };
                    return new QuoteDto { Symbol = s.ToUpperInvariant(), Price = 0m, UpdatedAt = now, Stale = true };
                }
            }
            catch
            {
                partial = true;
                if (_cache.TryGetValue<CacheItem>(key, out var fallback))
                    return new QuoteDto { Symbol = fallback.Symbol, Price = fallback.Price, UpdatedAt = fallback.UpdatedAt, Stale = true };
                return new QuoteDto { Symbol = s.ToUpperInvariant(), Price = 0m, UpdatedAt = now, Stale = true };
            }
        });

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        list.AddRange(results);
        return (list, partial);
    }
}