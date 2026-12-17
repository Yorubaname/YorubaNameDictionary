using System.Security.Claims;
using Api.Utilities;
using FluentAssertions;
using Xunit;

namespace Test.Filters
{
    public class AnonymousFilterGuardTest
    {
        private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());
        private static readonly ClaimsPrincipal SignedIn =
            new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "a@b.com")], "BasicAuthentication"));

        [Fact]
        public void Blocks_anonymous_filter_by_email() =>
            AnonymousFilterGuard.IsBlocked(Anonymous, null, "a@b.com").Should().BeTrue();

        [Fact]
        public void Allows_anonymous_blank_filter() =>
            AnonymousFilterGuard.IsBlocked(Anonymous, " ", "").Should().BeFalse();

        [Fact]
        public void Allows_anonymous_without_filters() =>
            AnonymousFilterGuard.IsBlocked(Anonymous, null, null).Should().BeFalse();

        [Fact]
        public void Allows_signed_in_filter_by_email() =>
            AnonymousFilterGuard.IsBlocked(SignedIn, "a@b.com").Should().BeFalse();
    }
}
