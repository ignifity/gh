using System.ClientModel;
using Xunit;

namespace Gatehouse.Hub.Tests;

public class RateLimitRetryTests
{
    private sealed class Limited(TimeSpan wait) : Exception("rate limited")
    {
        public TimeSpan Wait { get; } = wait;
    }

    private readonly List<TimeSpan> _delays = [];
    private readonly List<int> _waitAttempts = [];

    private RateLimitRetry Retry(int maxAttempts = 8, TimeSpan? maxTotalWait = null) => new(
        (exception, _) => exception is Limited limited ? limited.Wait : null,
        (wait, _) =>
        {
            _delays.Add(wait);
            return Task.CompletedTask;
        },
        maxAttempts,
        maxTotalWait);

    private static Func<CancellationToken, Task<string>> FailingTimes(int failures, TimeSpan wait)
    {
        var calls = 0;
        return _ =>
        {
            calls++;
            if (calls <= failures)
            {
                throw new Limited(wait);
            }

            return Task.FromResult($"answered on call {calls}");
        };
    }

    [Fact]
    public async Task A_call_that_works_first_time_never_waits()
    {
        var (result, waits) = await Retry().RunAsync(FailingTimes(0, TimeSpan.FromSeconds(5)), null, CancellationToken.None);

        Assert.Equal("answered on call 1", result);
        Assert.Equal(0, waits);
        Assert.Empty(_delays);
    }

    [Fact]
    public async Task A_rate_limited_call_waits_what_it_is_told_and_tries_again()
    {
        var (result, waits) = await Retry().RunAsync(
            FailingTimes(2, TimeSpan.FromSeconds(7)),
            (attempt, _) => _waitAttempts.Add(attempt),
            CancellationToken.None);

        Assert.Equal("answered on call 3", result);
        Assert.Equal(2, waits);
        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(7)], _delays);
        Assert.Equal([1, 2], _waitAttempts);
    }

    [Fact]
    public async Task Any_other_error_is_thrown_at_once()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Retry().RunAsync<string>(
            _ => throw new InvalidOperationException("not a rate limit"), null, CancellationToken.None));

        Assert.Empty(_delays);
    }

    [Fact]
    public async Task It_gives_up_after_the_attempt_limit_so_the_message_can_retry()
    {
        await Assert.ThrowsAsync<Limited>(() =>
            Retry(maxAttempts: 3).RunAsync(FailingTimes(10, TimeSpan.FromSeconds(1)), null, CancellationToken.None));

        Assert.Equal(2, _delays.Count);
    }

    [Fact]
    public async Task It_gives_up_rather_than_wait_past_the_total_bound()
    {
        await Assert.ThrowsAsync<Limited>(() =>
            Retry(maxTotalWait: TimeSpan.FromSeconds(25)).RunAsync(
                FailingTimes(10, TimeSpan.FromSeconds(10)), null, CancellationToken.None));

        Assert.Equal(2, _delays.Count); // 10 + 10 fits in 25; a third 10 would not
    }

    [Theory]
    [InlineData(1, 1.6, 2.4)]
    [InlineData(2, 3.2, 4.8)]
    [InlineData(4, 12.8, 19.2)]
    [InlineData(5, 24.0, 36.0)]
    [InlineData(9, 24.0, 36.0)]
    public void The_backoff_doubles_then_caps_with_jitter(int attempt, double lowSeconds, double highSeconds)
    {
        for (var i = 0; i < 50; i++)
        {
            var wait = RateLimitRetry.Backoff(attempt).TotalSeconds;
            Assert.InRange(wait, lowSeconds, highSeconds);
        }
    }

    [Fact]
    public void A_wait_asked_for_by_the_service_is_kept_within_sane_bounds()
    {
        Assert.Equal(RateLimitRetry.MinWait, RateLimitRetry.Clamp(TimeSpan.FromMilliseconds(200)));
        Assert.Equal(TimeSpan.FromSeconds(12), RateLimitRetry.Clamp(TimeSpan.FromSeconds(12)));
        Assert.Equal(RateLimitRetry.MaxWait, RateLimitRetry.Clamp(TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void The_Azure_rule_only_waits_out_a_429()
    {
        // A 429 needs a real HTTP response to construct, so that path is proven on the live run;
        // here: anything that is not a ClientResultException with status 429 is never retried.
        Assert.Null(RateLimitRetry.AzureOpenAI(new InvalidOperationException("boom"), 1));
        Assert.Null(RateLimitRetry.AzureOpenAI(new ClientResultException("no response, status 0"), 1));
    }
}
