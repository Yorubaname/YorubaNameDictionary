using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;
using YorubaOrganization.Application.Services;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Tenants;

namespace Test.Users
{
    public class UserServiceDisableTest
    {
        private const string Tenant = Tenants.YorubaWord;
        private static readonly DateTime Now = DateTime.UtcNow;

        private static User Lexicographer(string email, double? lastActiveDaysAgo = null, double createdDaysAgo = 100) =>
            new()
            {
                Email = email,
                Roles = ["BASIC_LEXICOGRAPHER"],
                CreatedAt = Now.AddDays(-createdDaysAgo),
                LastActive = lastActiveDaysAgo is { } d ? new() { [Tenant] = Now.AddDays(-d) } : [],
            };

        private static User Admin(string email, bool disabled = false, double lastActiveDaysAgo = 1) =>
            new()
            {
                Email = email,
                Roles = ["ADMIN"],
                Disabled = disabled,
                CreatedAt = Now.AddDays(-200),
                LastActive = new() { [Tenant] = Now.AddDays(-lastActiveDaysAgo) },
            };

        private static (UserService service, FakeUserRepository repo) Setup(params User[] users)
        {
            var repo = new FakeUserRepository(Tenant, users);
            return (new UserService(repo), repo);
        }

        [Fact]
        public async Task DisableInactive_DisablesStaleNonAdminWithSystem()
        {
            var stale = Lexicographer("stale@example.com", lastActiveDaysAgo: 15);
            var (service, _) = Setup(stale);

            var count = await service.DisableInactive(Tenant, Now, 14);

            count.Should().Be(1);
            stale.Disabled.Should().BeTrue();
            stale.DisabledBy.Should().Be("system");
        }

        [Fact]
        public async Task DisableInactive_KeepsRecentlyActiveUser()
        {
            var active = Lexicographer("active@example.com", lastActiveDaysAgo: 13);
            var (service, _) = Setup(active);

            (await service.DisableInactive(Tenant, Now, 14)).Should().Be(0);
            active.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task DisableInactive_UsesCreatedAtWhenNeverActive()
        {
            var neverActive = Lexicographer("never@example.com", createdDaysAgo: 15);
            var brandNew = Lexicographer("brandnew@example.com", createdDaysAgo: 2);
            var (service, _) = Setup(neverActive, brandNew);

            await service.DisableInactive(Tenant, Now, 14);

            neverActive.Disabled.Should().BeTrue();
            brandNew.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task DisableInactive_SkipsAdmins()
        {
            var admin = Admin("admin@example.com", lastActiveDaysAgo: 100);
            var (service, _) = Setup(admin);

            await service.DisableInactive(Tenant, Now, 14);

            admin.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task DisableInactive_SkipsRecentlyReEnabledUser()
        {
            var reEnabled = Lexicographer("back@example.com", lastActiveDaysAgo: 30);
            reEnabled.ReEnabledAt = Now.AddDays(-1);
            var (service, _) = Setup(reEnabled);

            await service.DisableInactive(Tenant, Now, 14);

            reEnabled.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task DisableInactive_IgnoresOtherTenantsActivity()
        {
            var user = Lexicographer("split@example.com", lastActiveDaysAgo: 20);
            user.LastActive[Tenants.YorubaNames] = Now.AddDays(-1);
            var (service, _) = Setup(user);

            await service.DisableInactive(Tenant, Now, 14);

            user.Disabled.Should().BeTrue();
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task DisableInactive_DoesNothingWhenDaysNotPositive(int days)
        {
            var stale = Lexicographer("stale@example.com", lastActiveDaysAgo: 100);
            var (service, _) = Setup(stale);

            (await service.DisableInactive(Tenant, Now, days)).Should().Be(0);
            stale.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task Disable_RefusesWhenSelectionIncludesActingAdmin()
        {
            var other = Lexicographer("a@example.com", lastActiveDaysAgo: 1);
            var (service, _) = Setup(other, Admin("me@example.com"), Admin("second@example.com"));

            var result = await service.Disable(["a@example.com", "me@example.com"], "ME@example.com");

            result.Ok.Should().BeFalse();
            result.Error.Should().Be("You cannot disable your own account.");
            other.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task Disable_RefusesLastEnabledAdmin()
        {
            var lastAdmin = Admin("last@example.com");
            var (service, _) = Setup(Admin("me@example.com", disabled: true), lastAdmin);

            var result = await service.Disable(["last@example.com"], "someone@example.com");

            result.Ok.Should().BeFalse();
            result.Error.Should().Be("At least one admin must stay enabled.");
            lastAdmin.Disabled.Should().BeFalse();
        }

        [Fact]
        public async Task Disable_DisablesSelectedUsersRecordingTheAdmin()
        {
            var a = Lexicographer("a@example.com", lastActiveDaysAgo: 1);
            var (service, _) = Setup(a, Admin("me@example.com"));

            var result = await service.Disable(["a@example.com"], "me@example.com");

            result.Should().Be(new UserStateChange(true, 1, null));
            a.Disabled.Should().BeTrue();
            a.DisabledBy.Should().Be("me@example.com");
        }

        [Fact]
        public async Task Enable_SetsReEnabledAtOnlyForDisabledUsers()
        {
            var disabled = Lexicographer("off@example.com");
            disabled.Disabled = true;
            var enabled = Lexicographer("on@example.com");
            var (service, _) = Setup(disabled, enabled, Admin("me@example.com"));

            var result = await service.Enable(["off@example.com", "on@example.com"], "me@example.com");

            result.Changed.Should().Be(1);
            disabled.Disabled.Should().BeFalse();
            disabled.ReEnabledAt.Should().NotBeNull();
            enabled.ReEnabledAt.Should().BeNull();
        }
    }
}
