namespace SupplyGrid.Api.Security;

public enum LoginMode
{
    // Tokens from Microsoft Entra ID, for a deployed API.
    Entra,

    // Tokens signed with a local key, for running on your own computer and for tests. Free, and no
    // Microsoft account is needed. Refused anywhere except the Development environment.
    Development,
}

// Settings from the "Authentication" section, normally set with environment variables such as
// Authentication__Mode.
public class LoginOptions
{
    public const string Section = "Authentication";

    // The values every development token must carry, so a token made for something else is refused.
    public const string DevelopmentIssuer = "supplygrid-development";
    public const string DevelopmentAudience = "supplygrid-api";

    public LoginMode? Mode { get; set; }

    public EntraLoginOptions Entra { get; set; } = new();

    public DevelopmentLoginOptions Development { get; set; } = new();
}

public class EntraLoginOptions
{
    public string Instance { get; set; } = "https://login.microsoftonline.com/";

    // The directory (tenant) id of the Entra tenant the API is registered in.
    public string TenantId { get; set; } = string.Empty;

    // The API's application id URI, such as api://supplygrid. Tokens must be issued for it.
    public string Audience { get; set; } = string.Empty;
}

public class DevelopmentLoginOptions
{
    // A random key of at least 32 bytes, written in base64. It lives in .env, never in a committed file.
    public string SigningKey { get; set; } = string.Empty;
}
