using Microsoft.Extensions.Options;

namespace SupplyGrid.Api.Monitoring;

public class MonitoringOptions
{
    public const string Section = "Monitoring";

    // A request that takes longer than this is logged as a warning. One second is far longer than any
    // SupplyGrid request should take on a healthy system, so a warning always deserves a look.
    public TimeSpan SlowRequestAfter { get; set; } = TimeSpan.FromSeconds(1);
}

public class MonitoringOptionsValidator : IValidateOptions<MonitoringOptions>
{
    public static readonly TimeSpan Shortest = TimeSpan.FromMilliseconds(10);
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(1);

    public ValidateOptionsResult Validate(string? name, MonitoringOptions options) =>
        options.SlowRequestAfter < Shortest || options.SlowRequestAfter > Longest
            ? ValidateOptionsResult.Fail(
                $"Monitoring:SlowRequestAfter must be between {Shortest.TotalMilliseconds} ms and {Longest.TotalSeconds} seconds, but is {options.SlowRequestAfter}.")
            : ValidateOptionsResult.Success;
}
