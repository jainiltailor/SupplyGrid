using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Tests.Inventory;

public class ReservationOptionsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly ReservationOptionsValidator validator = new();

    [Fact]
    public void The_api_holds_reservations_for_15_minutes_and_checks_every_30_seconds()
    {
        var options = factory.Services.GetRequiredService<IOptions<ReservationOptions>>().Value;

        Assert.Equal(TimeSpan.FromMinutes(15), options.HoldFor);
        Assert.Equal(TimeSpan.FromSeconds(30), options.CheckEvery);
    }

    [Fact]
    public void The_chosen_settings_are_valid()
    {
        Assert.True(validator.Validate(null, new ReservationOptions()).Succeeded);
    }

    [Theory]
    [InlineData("00:00:59")]
    [InlineData("00:00:00")]
    [InlineData("-00:15:00")]
    [InlineData("1.00:00:01")]
    public void An_unreasonable_time_limit_is_rejected(string holdFor)
    {
        var result = validator.Validate(null, new ReservationOptions { HoldFor = TimeSpan.Parse(holdFor) });

        Assert.True(result.Failed);
        Assert.Contains("Reservations:HoldFor must be between 1 minute and 24 hours", result.FailureMessage);
    }

    [Theory]
    [InlineData("00:01:00")]
    [InlineData("1.00:00:00")]
    public void The_shortest_and_longest_time_limits_are_allowed(string holdFor)
    {
        Assert.True(validator.Validate(null, new ReservationOptions { HoldFor = TimeSpan.Parse(holdFor) }).Succeeded);
    }

    [Fact]
    public void Checking_less_often_than_the_time_limit_is_rejected()
    {
        var result = validator.Validate(null, new ReservationOptions { HoldFor = TimeSpan.FromMinutes(2), CheckEvery = TimeSpan.FromMinutes(3) });

        Assert.True(result.Failed);
        Assert.Contains("must be shorter than Reservations:HoldFor", result.FailureMessage);
    }

    [Fact]
    public void The_api_refuses_to_start_with_a_mistyped_time_limit()
    {
        // "00:00:15" is 15 seconds, an easy slip when 15 minutes ("00:15:00") was meant.
        using var mistyped = factory.WithWebHostBuilder(builder => builder.UseSetting("Reservations:HoldFor", "00:00:15"));

        var exception = Assert.Throws<OptionsValidationException>(() => mistyped.CreateClient());

        Assert.Contains("but is 00:00:15", exception.Message);
    }
}
