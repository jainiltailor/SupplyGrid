namespace SupplyGrid.Api.Inventory;

// Settings from the "Reservations" section of appsettings.json.
public class ReservationOptions
{
    public const string Section = "Reservations";

    // How long a reservation holds stock before it is released automatically.
    public TimeSpan HoldFor { get; set; } = TimeSpan.FromMinutes(15);
}
