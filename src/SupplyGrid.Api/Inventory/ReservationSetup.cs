using Microsoft.Extensions.Options;

namespace SupplyGrid.Api.Inventory;

public static class ReservationSetup
{
    public static void AddReservations(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ReservationOptions.Section);

        // The settings are checked now, while services are being set up, so a mistake stops the API before
        // it starts anything, with a clear message. Checking later, once the API is already starting, let
        // the error race against the shutdown and sometimes arrive as an unrelated "object disposed" error.
        var options = section.Get<ReservationOptions>() ?? new ReservationOptions();
        var validator = new ReservationOptionsValidator();
        var result = validator.Validate(Options.DefaultName, options);
        if (result.Failed)
        {
            throw new OptionsValidationException(ReservationOptions.Section, typeof(ReservationOptions), result.Failures);
        }

        services.AddOptions<ReservationOptions>().Bind(section);
        services.AddSingleton<IValidateOptions<ReservationOptions>>(validator);
        services.AddHostedService<ReservationExpiryService>();
    }
}
