namespace FlightBridge.Core.WebSocket;

/// <summary>
/// Simple token bucket rate limiter for per-client command throttling.
/// </summary>
public sealed class RateLimiter
{
    private readonly int _maxTokens;
    private readonly TimeSpan _refillInterval;
    private int _tokens;
    private DateTimeOffset _lastRefill;
    private readonly object _lock = new();

    /// <summary>
    /// Creates a rate limiter with specified capacity and refill rate.
    /// </summary>
    /// <param name="maxTokens">Maximum number of tokens (commands) allowed in burst</param>
    /// <param name="refillIntervalMs">Time in milliseconds to refill one token</param>
    public RateLimiter(int maxTokens, int refillIntervalMs)
    {
        _maxTokens = maxTokens;
        _tokens = maxTokens;
        _refillInterval = TimeSpan.FromMilliseconds(refillIntervalMs);
        _lastRefill = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Attempts to consume a token. Returns true if allowed, false if rate limited.
    /// </summary>
    public bool TryConsume()
    {
        lock (_lock)
        {
            RefillTokens();

            if (_tokens > 0)
            {
                _tokens--;
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Gets the current number of available tokens.
    /// </summary>
    public int AvailableTokens
    {
        get
        {
            lock (_lock)
            {
                RefillTokens();
                return _tokens;
            }
        }
    }

    private void RefillTokens()
    {
        var now = DateTimeOffset.UtcNow;
        var elapsed = now - _lastRefill;

        if (elapsed >= _refillInterval)
        {
            var tokensToAdd = (int)(elapsed.TotalMilliseconds / _refillInterval.TotalMilliseconds);
            _tokens = Math.Min(_maxTokens, _tokens + tokensToAdd);
            _lastRefill = now;
        }
    }
}
