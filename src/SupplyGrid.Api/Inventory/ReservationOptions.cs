namespace SupplyGrid.Api.Inventory;

// Settings from the "Reservations" section of appsettings.json.
public class ReservationOptions
{
    public const string Section = "Reservations";

    // How long a reservation holds stock before it is released automatically.
    public TimeSpan HoldFor { get; set; } = TimeSpan.FromMinutes(15);

    // How often the background service looks for expired reservations. A reservation is released
    // at most this long after it expires.
    public TimeSpan CheckEvery { get; set; } = TimeSpan.FromSeconds(30);
}
