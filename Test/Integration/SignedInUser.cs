using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using MongoDB.Driver;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Enums;

namespace Test.Integration;

/// <summary>
/// Lexicographers that integration tests can sign in as (Basic auth), alongside <see cref="SignedInAdmin"/>.
/// Users are stored per tenant, so seed them into every tenant database the test calls.
/// </summary>
public static class SignedInUser
{
    public const string ProLexicographer = "integration-prolex@example.com";
    public const string BasicLexicographer = "integration-basiclex@example.com";
    private const string Password = "Password@135";
    private const string UsersCollection = "Users";

    public static async Task SeedAsync(IMongoDatabase database)
    {
        await Seed(database, ProLexicographer, Role.PRO_LEXICOGRAPHER);
        await Seed(database, BasicLexicographer, Role.BASIC_LEXICOGRAPHER);
    }

    public static Task RemoveAsync(IMongoDatabase database) =>
        database.GetCollection<User>(UsersCollection)
            .DeleteManyAsync(u => u.Email == ProLexicographer || u.Email == BasicLexicographer);

    public static HttpRequestMessage SignInAs(this HttpRequestMessage request, string email)
    {
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{email}:{Password}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
        return request;
    }

    private static Task Seed(IMongoDatabase database, string email, Role role) =>
        database.GetCollection<User>(UsersCollection).InsertOneAsync(new User
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            Email = email,
            Username = email,
            Password = BCrypt.Net.BCrypt.HashPassword(Password),
            Roles = [role.ToString()]
        });
}
