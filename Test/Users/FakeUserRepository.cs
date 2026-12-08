using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using YorubaOrganization.Core.Dto.Request;
using YorubaOrganization.Core.Dto.Response;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Repositories;
using YorubaOrganization.Core.Tenants;

namespace Test.Users
{
    /// <summary>
    /// In-memory users for one database. Mirrors the state rules of UserRepository.SetDisabled.
    /// </summary>
    public class FakeUserRepository(string currentTenant, params User[] users) : IUserRepository
    {
        public List<User> Users { get; } = [.. users];

        /// <summary>Which tenants share a database; by default each tenant has its own.</summary>
        public List<string[]> DatabaseGroups { get; set; } = [.. Tenants.All.Select(t => new[] { t })];

        public IReadOnlyList<IReadOnlyList<string>> TenantsByDatabase() => DatabaseGroups;

        public string CurrentTenant { get; } = currentTenant;

        private User? Find(string email) =>
            Users.SingleOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));

        // The users live in the database of CurrentTenant's group; any other tenant's database is empty here.
        private bool InThisDatabase(string tenant) =>
            DatabaseGroups.Single(g => g.Contains(CurrentTenant)).Contains(tenant);

        public Task<List<User>> ListEnabledNonAdmins(string tenant) =>
            Task.FromResult(InThisDatabase(tenant) ? Users.Where(u => !u.Disabled && !u.IsAdmin).ToList() : []);

        public Task<long> SetDisabled(string tenant, IReadOnlyCollection<string> emails, bool disabled, string by)
        {
            if (!InThisDatabase(tenant))
            {
                return Task.FromResult(0L);
            }
            long changed = 0;
            foreach (var user in emails.Select(Find).Where(u => u != null && u.Disabled != disabled))
            {
                user!.Disabled = disabled;
                if (disabled)
                {
                    user.DisabledAt = DateTime.UtcNow;
                    user.DisabledBy = by;
                }
                else
                {
                    user.DisabledAt = null;
                    user.DisabledBy = null;
                    user.ReEnabledAt = DateTime.UtcNow;
                }
                changed++;
            }
            return Task.FromResult(changed);
        }

        public Task<List<User>> GetUsersByEmails(IReadOnlyCollection<string> emails) =>
            Task.FromResult(emails.Select(Find).Where(u => u != null).Select(u => u!).ToList());

        public Task<long> CountEnabledAdmins() =>
            Task.FromResult((long)Users.Count(u => u.IsAdmin && !u.Disabled));

        public Task<User> GetUserByEmail(string email) => Task.FromResult(Find(email)!);
        public Task Create(User newUser) => throw new NotSupportedException();
        public Task<bool> DeleteBy(string email) => throw new NotSupportedException();
        public Task<bool> Update(string email, UpdateUserDto update) => throw new NotSupportedException();
        public Task<IEnumerable<UserDto>> List() => throw new NotSupportedException();
        public Task<int> CountUsers() => throw new NotSupportedException();
        public Task TouchLastActive(string email, string tenant) => throw new NotSupportedException();
        public Task<Dictionary<string, Dictionary<string, DateTime>>> GetLastActiveAcrossTenants() => throw new NotSupportedException();
    }
}
