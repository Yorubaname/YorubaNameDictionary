using System;
using FluentAssertions;
using Xunit;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Tenants;

namespace Test.Users
{
    public class UserInactivityTest
    {
        [Fact]
        public void InactivityBaseline_UsesLatestOfCreatedReEnabledAndTenantActivity()
        {
            var now = DateTime.UtcNow;
            var user = new User
            {
                Email = "lex@example.com",
                CreatedAt = now.AddDays(-40),
                ReEnabledAt = now.AddDays(-20),
                LastActive = new()
                {
                    [Tenants.YorubaWord] = now.AddDays(-30),
                    [Tenants.YorubaNames] = now.AddDays(-1),
                },
            };

            user.InactivityBaseline(Tenants.YorubaWord).Should().BeCloseTo(now.AddDays(-20), TimeSpan.FromSeconds(1));
        }

        [Fact]
        public void InactivityBaseline_IsCreatedAtWhenNeverActiveNorReEnabled()
        {
            var created = DateTime.UtcNow.AddDays(-3);
            var user = new User { Email = "new@example.com", CreatedAt = created };

            user.InactivityBaseline(Tenants.YorubaWord).Should().BeCloseTo(created, TimeSpan.FromSeconds(1));
        }
    }
}
