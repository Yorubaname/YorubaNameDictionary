using System.Security.Claims;

namespace Api.Utilities;

/// <summary>
/// Filtering entries by who submitted or edited them takes an email address, and the result would tell an
/// anonymous caller whether that address contributed. Only signed-in callers may do it.
/// </summary>
public static class AnonymousFilterGuard
{
    public static bool IsBlocked(ClaimsPrincipal user, params string?[] personFilters) =>
        user.Identity?.IsAuthenticated != true && personFilters.Any(filter => !string.IsNullOrWhiteSpace(filter));
}
