using Microsoft.Extensions.Options;

namespace SupplyGrid.Api.Inventory;

// Settings from the "Reservations" section of appsettings.json. They can be changed there, or with
// environment variables such as Reservations__HoldFor, without changing code.
public class ReservationOptions
{
    public const string Section = "Reservations";

    // How long a reservation holds stock before it is released automatically.
    //
    // The time limit is 15 minutes:
    // - Long enough to finish a checkout, including typing card details and a bank's security check.
    // - Short enough that stock in abandoned baskets is back on sale quickly during a busy sale.
    // - The same order of time customers already expect from tickets and online shops.
    public TimeSpan HoldFor { get; set; } = TimeSpan.FromMinutes(15);

    // How often the background service looks for expired reservations. A reservation is released
    // at most this long after it expires.
    public TimeSpan CheckEvery { get; set; } = TimeSpan.FromSeconds(30);
}

// Checked when the API starts, so a typing mistake in the settings stops it starting with a clear
// message, instead of quietly holding stock for a second or for a year.
public sealed class ReservationOptionsValidator : IValidateOptions<ReservationOptions>
{
    public static readonly TimeSpan ShortestHold = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LongestHold = TimeSpan.FromHours(24);
    public static readonly TimeSpan ShortestCheck = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan LongestCheck = TimeSpan.FromMinutes(5);

    public ValidateOptionsResult Validate(string? name, ReservationOptions options)
    {
        var errors = new List<string>();

        if (options.HoldFor < ShortestHold || options.HoldFor > LongestHold)
        {
            errors.Add($"Reservations:HoldFor must be between 1 minute and 24 hours, but is {options.HoldFor}.");
        }

        if (options.CheckEvery < ShortestCheck || options.CheckEvery > LongestCheck)
        {
            errors.Add($"Reservations:CheckEvery must be between 1 second and 5 minutes, but is {options.CheckEvery}.");
        }
        else if (options.CheckEvery >= options.HoldFor)
        {
            errors.Add("Reservations:CheckEvery must be shorter than Reservations:HoldFor, or reservations would be held well past their time.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
