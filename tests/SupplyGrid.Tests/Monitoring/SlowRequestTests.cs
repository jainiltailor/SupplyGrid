using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupplyGrid.Api.Monitoring;

namespace SupplyGrid.Tests.Monitoring;

public class SlowRequestTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    // Every reading of the stopwatch is a fixed step later, so each request seems to take exactly that long.
    private sealed class SteppingClock(TimeSpan step) : TimeProvider
    {
        private long ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Add(ref ticks, step.Ticks);
    }

    private (HttpClient Client, LogCollector Logs) StartApi(TimeSpan requestTakes)
    {
        var logs = new LogCollector();
        var api = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(new SteppingClock(requestTakes)));
        });
        return (api.CreateClient(), logs);
    }

    private static List<LogCollector.Entry> SlowWarnings(LogCollector logs) =>
        logs.Entries.Where(e => e.Category == typeof(SlowRequestLogging).FullName).ToList();

    [Fact]
    public void Requests_slower_than_one_second_are_reported()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), factory.Services.GetRequiredService<IOptions<MonitoringOptions>>().Value.SlowRequestAfter);
    }

    [Fact]
    public async Task A_slow_request_is_logged_as_a_warning_with_its_route()
    {
        var (client, logs) = StartApi(TimeSpan.FromMilliseconds(1500));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/orders/{Guid.NewGuid()}")).StatusCode);

        var warning = Assert.Single(SlowWarnings(logs));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Equal("Slow request: GET /orders/{id:guid} took 1500 ms and returned 401. The limit is 1000 ms.", warning.Message);
        Assert.NotNull(warning.TraceId);
    }

    [Fact]
    public async Task A_request_within_the_limit_is_not_reported()
    {
        var (client, logs) = StartApi(TimeSpan.FromSeconds(1));

        await client.GetAsync("/warehouses");

        Assert.Empty(SlowWarnings(logs));
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("00:00:00.009")]
    [InlineData("00:01:00.001")]
    public void An_unreasonable_limit_is_rejected(string limit)
    {
        var result = new MonitoringOptionsValidator().Validate(null, new MonitoringOptions { SlowRequestAfter = TimeSpan.Parse(limit) });

        Assert.True(result.Failed);
        Assert.Contains("Monitoring:SlowRequestAfter must be between 10 ms and 60 seconds", result.FailureMessage);
    }

    [Fact]
    public void The_api_refuses_to_start_with_an_unreasonable_limit()
    {
        using var api = factory.WithWebHostBuilder(builder => builder.UseSetting("Monitoring:SlowRequestAfter", "00:00:00"));

        var error = Assert.Throws<OptionsValidationException>(() => api.CreateClient());
        Assert.Contains("Monitoring:SlowRequestAfter", error.Message);
    }
}
