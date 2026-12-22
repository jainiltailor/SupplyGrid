using Microsoft.Extensions.Options;

namespace SupplyGrid.Api.Monitoring;

public static class MonitoringSetup
{
    public static void AddMonitoring(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(MonitoringOptions.Section);

        // Checked now, like the reservation settings, so a mistake stops the API with a clear message.
        var options = section.Get<MonitoringOptions>() ?? new MonitoringOptions();
        var result = new MonitoringOptionsValidator().Validate(Options.DefaultName, options);
        if (result.Failed)
        {
            throw new OptionsValidationException(MonitoringOptions.Section, typeof(MonitoringOptions), result.Failures);
        }

        services.AddOptions<MonitoringOptions>().Bind(section);
    }
}
