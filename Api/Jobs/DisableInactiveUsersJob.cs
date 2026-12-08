using Api.Configuration;
using Hangfire;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using YorubaOrganization.Application.Services;

namespace Api.Jobs
{
    /// <summary>
    /// Disables non-admin users who have not been active in a dashboard for the configured number of days.
    /// Runs without an HTTP request, so it names every tenant explicitly instead of relying on the request host.
    /// </summary>
    public class DisableInactiveUsersJob(
        UserService userService,
        IOptions<InactiveUsersConfig> config,
        ILogger<DisableInactiveUsersJob> logger)
    {
        public const string RecurringJobId = "disable-inactive-users";

        [AutomaticRetry(Attempts = 2)]
        public async Task ExecuteAsync()
        {
            var days = config.Value.DisableAfterDays;
            if (days <= 0)
            {
                logger.LogWarning("InactiveUsers.Skipped reason=disable-after-days-not-positive days={Days}", days);
                return;
            }

            foreach (var tenant in YorubaOrganization.Core.Tenants.Tenants.All)
            {
                try
                {
                    var count = await userService.DisableInactive(tenant, DateTime.UtcNow, days);
                    logger.LogInformation("InactiveUsers.Disabled tenant={Tenant} count={Count} days={Days}", tenant, count, days);
                }
                catch (Exception ex) when (ex is KeyNotFoundException or MongoException)
                {
                    logger.LogWarning(ex, "InactiveUsers.TenantFailed tenant={Tenant}", tenant);
                }
            }
        }
    }
}
