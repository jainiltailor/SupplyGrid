namespace SupplyGrid.Api.Inventory;

public class Warehouse
{
    // The retailer has exactly three warehouses. They are created by the AddWarehousesAndStock migration.
    public static readonly Warehouse North = new(Guid.Parse("0197f0a0-0000-7000-8000-000000000001"), "NTH", "North warehouse");
    public static readonly Warehouse Midlands = new(Guid.Parse("0197f0a0-0000-7000-8000-000000000002"), "MID", "Midlands warehouse");
    public static readonly Warehouse South = new(Guid.Parse("0197f0a0-0000-7000-8000-000000000003"), "STH", "South warehouse");

    public static readonly IReadOnlyList<Warehouse> All = [North, Midlands, South];

    // Used by Entity Framework when it reads a warehouse from the database.
    private Warehouse()
    {
    }

    private Warehouse(Guid id, string code, string name)
    {
        Id = id;
        Code = code;
        Name = name;
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;
}
