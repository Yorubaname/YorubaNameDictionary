using System;
using System.Threading.Tasks;
using Api.Configuration;
using Api.Jobs;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Test.Users;
using Xunit;
using YorubaOrganization.Application.Services;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Tenants;

namespace Test.Jobs
{
    // Production layout: the names and dictionary tenants share one database (one Users collection); Igbo has its own.
    public class DisableInactiveUsersJobTest
    {
        private static readonly DateTime Now = DateTime.UtcNow;

        private static User Lexicographer(string email, params (string tenant, double daysAgo)[] activity)
        {
            var user = new User { Email = email, Roles = ["BASIC_LEXICOGRAPHER"], CreatedAt = Now.AddDays(-100) };
            foreach (var (tenant, daysAgo) in activity)
            {
                user.LastActive[tenant] = Now.AddDays(-daysAgo);
            }
            return user;
        }

        private static async Task RunSharedDatabaseJob(params User[] users)
        {
            var repo = new FakeUserRepository(Tenants.YorubaNames, users)
            {
                DatabaseGroups = [[Tenants.YorubaNames, Tenants.YorubaWord], [Tenants.IgboNames]],
            };
            var job = new DisableInactiveUsersJob(
                new UserService(repo),
                Options.Create(new InactiveUsersConfig { DisableAfterDays = 14 }),
                NullLogger<DisableInactiveUsersJob>.Instance);
            await job.ExecuteAsync();
        }

        [Fact]
        public async Task SharedDatabase_KeepsUserActiveOnlyOnNames()
        {
            var namesOnly = Lexicographer("names@example.com", (Tenants.YorubaNames, 0.04));

            await RunSharedDatabaseJob(namesOnly);

            namesOnly.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task SharedDatabase_KeepsUserActiveOnlyOnTheDictionary()
        {
            var dictionaryOnly = Lexicographer("dict@example.com", (Tenants.YorubaWord, 0.04));

            await RunSharedDatabaseJob(dictionaryOnly);

            dictionaryOnly.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task SharedDatabase_DisablesUserInactiveOnEveryTenantSharingIt()
        {
            var stale = Lexicographer("stale@example.com", (Tenants.YorubaNames, 30), (Tenants.YorubaWord, 20));

            await RunSharedDatabaseJob(stale);

            stale.Disabled.Should().BeTrue();
            stale.DisabledBy.Should().Be("system");
        }
    }
}
