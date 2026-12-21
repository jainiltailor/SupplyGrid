namespace SupplyGrid.Api.Security;

// The roles a login token can carry. With Microsoft Entra ID these are the API's app roles,
// which arrive in the token's "roles" claim.
public static class Roles
{
    // The customer website, signing in as an application: checks stock and reserves it.
    public const string Website = "Website";

    // Warehouse staff: also receive deliveries and see what each warehouse holds.
    public const string Staff = "Staff";

    // Operations managers: everything staff can do, plus managing the product catalogue.
    public const string Manager = "Manager";
}

// Named rules saying which roles may use an endpoint.
public static class Policies
{
    public const string CanReserve = nameof(CanReserve);
    public const string CanManageStock = nameof(CanManageStock);
    public const string CanManageCatalogue = nameof(CanManageCatalogue);
    public const string CanReadAuditLog = nameof(CanReadAuditLog);
}
