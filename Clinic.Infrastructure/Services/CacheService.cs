using System.Collections.Concurrent;
using System.Text.Json;
using Clinic.Application.Interfaces;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Clinic.Infrastructure.Services;

public class CacheService : ICacheService
{
    private readonly ConcurrentDictionary<string, DateTime> _keys = new();
    private readonly IDistributedCache _cache;
    private readonly IConnectionMultiplexer? _redis;
    private readonly string _instancePrefix;
    private readonly ILogger<CacheService> _logger;

    public CacheService(
        IDistributedCache cache,
        ILogger<CacheService> logger,
        IConnectionMultiplexer? redis = null,
        IOptions<RedisCacheOptions>? redisOptions = null)
    {
        _cache = cache;
        _logger = logger;
        _redis = redis;
        _instancePrefix = redisOptions?.Value.InstanceName ?? string.Empty;
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        var bytes = await _cache.GetAsync(key, cancellationToken);
        if (bytes is null || bytes.Length == 0) return default;
        return JsonSerializer.Deserialize<T>(bytes);
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl };
        await _cache.SetAsync(key, bytes, options, cancellationToken);

        var now = DateTime.UtcNow;
        _keys[key] = now.Add(ttl);
        if (_keys.Count > 1000)
            PruneExpiredKeys(now);
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        await _cache.RemoveAsync(key, cancellationToken);
        _keys.TryRemove(key, out _);
    }

    public async Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        if (_redis is not null && _redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var endpoints = _redis.GetEndPoints();
                foreach (var endpoint in endpoints)
                {
                    var server = _redis.GetServer(endpoint);
                    if (!server.IsConnected || server.IsReplica) continue;

                    var pattern = _instancePrefix + prefix + "*";
                    var keysToDelete = new List<RedisKey>();
                    await foreach (var key in server.KeysAsync(pattern: pattern))
                    {
                        keysToDelete.Add(key);
                        if (keysToDelete.Count >= 500)
                        {
                            await db.KeyDeleteAsync(keysToDelete.ToArray());
                            keysToDelete.Clear();
                        }
                    }
                    if (keysToDelete.Count > 0)
                        await db.KeyDeleteAsync(keysToDelete.ToArray());
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis prefix invalidation failed for prefix {Prefix}; falling back to local keys.", prefix);
            }
        }

        PruneExpiredKeys(DateTime.UtcNow);
        var matches = _keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        foreach (var key in matches)
        {
            try
            {
                await _cache.RemoveAsync(key, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to remove local cache key {CacheKey}", key);
            }
            _keys.TryRemove(key, out _);
        }
    }

    private void PruneExpiredKeys(DateTime utcNow)
    {
        foreach (var entry in _keys)
        {
            if (entry.Value <= utcNow)
                _keys.TryRemove(entry.Key, out _);
        }
    }
}
