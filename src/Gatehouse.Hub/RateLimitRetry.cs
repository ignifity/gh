using System.ClientModel;
using System.Globalization;

namespace Gatehouse.Hub;

/// <summary>
/// Waits out rate limiting on one call and tries that call again, instead of letting the error
/// fail the whole work message. Proven necessary on 6 Nov 2026: a five framework card makes
/// about 140 judge calls, four at a time, against a deployment limited to 50 requests a minute;
/// the 429 failed the message twice and the run only finished on the third delivery, close to
/// the queue's limit of five. The SDK's own few retries were not enough.
///
/// The wait is what Azure asks for (retry-after-ms, x-ms-retry-after-ms or Retry-After), or an
/// exponential backoff with jitter when it does not say, so four calls limited together do not
/// retry in lockstep. Bounded twice: a number of attempts and a total wait per call. Past either
/// bound the error is thrown, the message is abandoned and Service Bus retries it; persisted
/// findings are skipped on the resume, so nothing is judged twice.
///
/// The decision of what is retryable and for how long is a function, so the logic is tested
/// without constructing SDK responses.
/// </summary>
public sealed class RateLimitRetry(
    Func<Exception, int, TimeSpan?> retryAfter,
    Func<TimeSpan, CancellationToken, Task> delay,
    int maxAttempts = 8,
    TimeSpan? maxTotalWait = null)
{
    public static readonly TimeSpan MinWait = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan BackoffCap = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _maxTotalWait = maxTotalWait ?? TimeSpan.FromMinutes(3);

    /// <summary>Runs the operation; returns its result and how many times it waited.</summary>
    public async Task<(T Result, int Waits)> RunAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        Action<int, TimeSpan>? onWait,
        CancellationToken cancellationToken)
    {
        var waited = TimeSpan.Zero;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return (await operation(cancellationToken), attempt - 1);
            }
            catch (Exception exception) when (
                attempt < maxAttempts
                && retryAfter(exception, attempt) is { } wait
                && waited + wait <= _maxTotalWait)
            {
                onWait?.Invoke(attempt, wait);
                waited += wait;
                await delay(wait, cancellationToken);
            }
        }
    }

    /// <summary>The production rule for Azure OpenAI: only HTTP 429 is waited out; the wait is
    /// the one the service asks for, else a backoff. Everything else is thrown at once.</summary>
    public static TimeSpan? AzureOpenAI(Exception exception, int attempt)
    {
        if (exception is not ClientResultException { Status: 429 } limited)
        {
            return null;
        }

        var headers = limited.GetRawResponse()?.Headers;
        if (headers is not null)
        {
            if (headers.TryGetValue("retry-after-ms", out var ms) && TryNumber(ms, out var msValue))
            {
                return Clamp(TimeSpan.FromMilliseconds(msValue));
            }

            if (headers.TryGetValue("x-ms-retry-after-ms", out var xms) && TryNumber(xms, out var xmsValue))
            {
                return Clamp(TimeSpan.FromMilliseconds(xmsValue));
            }

            if (headers.TryGetValue("Retry-After", out var seconds) && TryNumber(seconds, out var secondsValue))
            {
                return Clamp(TimeSpan.FromSeconds(secondsValue));
            }
        }

        return Backoff(attempt);
    }

    /// <summary>2, 4, 8, 16, then 30 seconds, each times a random 0.8 to 1.2.</summary>
    public static TimeSpan Backoff(int attempt)
    {
        var seconds = Math.Min(BackoffCap.TotalSeconds, Math.Pow(2, Math.Clamp(attempt, 1, 10)));
        var jitter = 0.8 + (Random.Shared.NextDouble() * 0.4);
        return TimeSpan.FromSeconds(seconds * jitter);
    }

    public static TimeSpan Clamp(TimeSpan wait) =>
        wait < MinWait ? MinWait : wait > MaxWait ? MaxWait : wait;

    private static bool TryNumber(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0;
}
