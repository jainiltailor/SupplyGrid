using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace SupplyGrid.Api.Security;

public static class LoginSetup
{
    private const int MinimumKeyBytes = 32;

    public static void AddLogin(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var options = configuration.GetSection(LoginOptions.Section).Get<LoginOptions>() ?? new LoginOptions();

        // The settings are checked now, while the API starts, so a mistake stops it with a clear
        // message instead of turning every request into an error later.
        Action<JwtBearerOptions> useMode = options.Mode switch
        {
            LoginMode.Entra => UseEntra(options.Entra),
            LoginMode.Development => UseDevelopmentTokens(options.Development, environment),
            _ => throw new InvalidOperationException(
                "Authentication:Mode must be Entra or Development. For docker compose, check that .env has DEV_TOKEN_SIGNING_KEY."),
        };

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                // Roles come from the "roles" claim, the claim Entra ID uses for app roles.
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.RoleClaimType = "roles";
                jwt.TokenValidationParameters.NameClaimType = "name";

                // Every change is recorded with who made it, so a token that does not say who it is gets 401.
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        if (Actor.IdOf(context.Principal!) is null)
                        {
                            context.Fail("The token has no user id.");
                        }

                        return Task.CompletedTask;
                    },
                };
                useMode(jwt);
            });

        services.AddAuthorizationBuilder()
            // Locked by default: an endpoint nobody marked as public needs a login, so a new endpoint
            // can never be left open by mistake.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.CanReserve, policy => policy.RequireRole(Roles.Website, Roles.Staff, Roles.Manager))
            .AddPolicy(Policies.CanManageStock, policy => policy.RequireRole(Roles.Staff, Roles.Manager))
            // Only managers change the catalogue. A product's code and price are used by every order, so a
            // wrong price or a duplicate product would affect sales, not just one warehouse.
            .AddPolicy(Policies.CanManageCatalogue, policy => policy.RequireRole(Roles.Manager))
            // The history names the people who made each change, so only managers may read it.
            .AddPolicy(Policies.CanReadAuditLog, policy => policy.RequireRole(Roles.Manager));
    }

    private static Action<JwtBearerOptions> UseEntra(EntraLoginOptions entra)
    {
        if (string.IsNullOrWhiteSpace(entra.TenantId) || string.IsNullOrWhiteSpace(entra.Audience))
        {
            throw new InvalidOperationException("Authentication:Entra:TenantId and Authentication:Entra:Audience must both be set.");
        }

        // The API downloads Entra's public signing keys from this address and checks every token
        // was signed by Entra, issued by this tenant and meant for this API.
        var authority = $"{entra.Instance.TrimEnd('/')}/{entra.TenantId}/v2.0";
        return jwt =>
        {
            jwt.Authority = authority;
            jwt.Audience = entra.Audience;
        };
    }

    private static Action<JwtBearerOptions> UseDevelopmentTokens(DevelopmentLoginOptions development, IHostEnvironment environment)
    {
        // A signing key anyone with the .env file can use must never protect a deployed API.
        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"Development tokens are only allowed in the Development environment, not {environment.EnvironmentName}. Use Authentication:Mode Entra.");
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(development.SigningKey);
        }
        catch (FormatException)
        {
            key = [];
        }

        if (key.Length < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                $"Authentication:Development:SigningKey must be at least {MinimumKeyBytes} random bytes written in base64. See .env.example.");
        }

        return jwt =>
        {
            jwt.TokenValidationParameters.ValidIssuer = LoginOptions.DevelopmentIssuer;
            jwt.TokenValidationParameters.ValidAudience = LoginOptions.DevelopmentAudience;
            jwt.TokenValidationParameters.IssuerSigningKey = new SymmetricSecurityKey(key);
            jwt.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.HmacSha256];
            jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
        };
    }
}
