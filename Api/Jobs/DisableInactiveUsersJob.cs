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
    /// Tenants that share a database (in production, names and the dictionary) share each user's record, so they
    /// are checked together: activity on any of them keeps the user enabled.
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

            foreach (var tenants in userService.TenantsByDatabase())
            {
                var names = string.Join("+", tenants);
                try
                {
                    var count = await userService.DisableInactive(tenants, DateTime.UtcNow, days);
                    logger.LogInformation("InactiveUsers.Disabled tenants={Tenants} count={Count} days={Days}", names, count, days);
                }
                catch (Exception ex) when (ex is KeyNotFoundException or MongoException)
                {
                    logger.LogWarning(ex, "InactiveUsers.TenantFailed tenants={Tenants}", names);
                }
            }
        }
    }
}
