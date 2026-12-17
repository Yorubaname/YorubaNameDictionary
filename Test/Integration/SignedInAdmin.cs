using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using MongoDB.Driver;
using YorubaOrganization.Core.Entities;

namespace Test.Integration;

/// <summary>
/// An admin that integration tests can sign in as (Basic auth). Users are stored per tenant, so seed it
/// into every tenant database the test calls.
/// </summary>
public static class SignedInAdmin
{
    public const string Email = "integration-admin@example.com";
    private const string Password = "Password@135";
    private const string UsersCollection = "Users";

    public static Task SeedAsync(IMongoDatabase database) =>
        database.GetCollection<User>(UsersCollection).InsertOneAsync(new User
        {
            Email = Email,
            Username = Email,
            Password = BCrypt.Net.BCrypt.HashPassword(Password),
            Roles = ["ADMIN"]
        });

    public static Task RemoveAsync(IMongoDatabase database) =>
        database.GetCollection<User>(UsersCollection).DeleteManyAsync(u => u.Email == Email);

    public static HttpRequestMessage SignIn(this HttpRequestMessage request)
    {
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{Password}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
        return request;
    }
}
