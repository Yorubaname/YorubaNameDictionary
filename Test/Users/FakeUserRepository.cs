using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using YorubaOrganization.Core.Dto.Request;
using YorubaOrganization.Core.Dto.Response;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Repositories;

namespace Test.Users
{
    /// <summary>
    /// In-memory users for one tenant. Mirrors the state rules of UserRepository.SetDisabled.
    /// </summary>
    public class FakeUserRepository(string currentTenant, params User[] users) : IUserRepository
    {
        public List<User> Users { get; } = [.. users];

        public string CurrentTenant { get; } = currentTenant;

        private User? Find(string email) =>
            Users.SingleOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));

        public Task<List<User>> ListEnabledNonAdmins(string tenant) =>
            Task.FromResult(Users.Where(u => !u.Disabled && !u.IsAdmin).ToList());

        public Task<long> SetDisabled(string tenant, IReadOnlyCollection<string> emails, bool disabled, string by)
        {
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
