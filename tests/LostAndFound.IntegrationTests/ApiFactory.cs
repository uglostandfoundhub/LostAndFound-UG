using System.Net.Http.Headers;
using System.Net.Http.Json;
using LostAndFound.Domain.Constants;
using LostAndFound.Domain.Entities;
using LostAndFound.Domain.Enums;
using LostAndFound.Infrastructure.Data;
using LostAndFound.Shared.Dtos.Auth;
using LostAndFound.Shared.Dtos.Items;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LostAndFound.IntegrationTests;

/// <summary>
/// Hosts the real API in-process against an EF Core in-memory database, so tests need no SQL Server.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@test.local";
    public const string AdminPassword = "Admin#Test123";
    public const string Password = "Passw0rd!";

    private readonly string _dbName = $"laf-tests-{Guid.NewGuid()}";
    public string ContentRoot { get; } = Path.Combine(Path.GetTempPath(), $"laf-tests-{Guid.NewGuid()}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(ContentRoot);

        // "Testing" means appsettings.Development.json (with the real SQL Server connection) is not loaded.
        builder.UseEnvironment("Testing");
        builder.UseContentRoot(ContentRoot);
        builder.UseSetting("Jwt:Key", "integration-test-signing-key-that-is-long-enough-1234567890");
        builder.UseSetting("Jwt:Issuer", "LostAndFoundApi");
        builder.UseSetting("Jwt:Audience", "LostAndFoundClient");
        builder.UseSetting("SeedAdmin:Email", AdminEmail);
        builder.UseSetting("SeedAdmin:Password", AdminPassword);

        builder.ConfigureServices(services =>
        {
            var descriptor = services.Single(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
            services.Remove(descriptor);
            services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(_dbName));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(ContentRoot, recursive: true); } catch (IOException) { }
    }

    /// <summary>Registers a fresh student account and returns a client authenticated as them.</summary>
    public async Task<(HttpClient Client, AuthResponse Auth)> CreateUserAsync(string? role = null)
    {
        var email = $"user-{Guid.NewGuid():N}@test.local";
        var anon = CreateClient();
        var resp = await anon.PostAsJsonAsync("api/auth/register", new RegisterRequest
        {
            FullName = "Test User",
            Email = email,
            Password = Password
        });
        resp.EnsureSuccessStatusCode();

        if (role is not null && role != Roles.Student)
        {
            using var scope = Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByEmailAsync(email))!;
            await users.RemoveFromRoleAsync(user, Roles.Student);
            await users.AddToRoleAsync(user, role);
        }

        // Log in again so the token carries the current roles.
        return await LoginAsync(email, Password);
    }

    public async Task<(HttpClient Client, AuthResponse Auth)> LoginAsync(string email, string password)
    {
        var client = CreateClient();
        var resp = await client.PostAsJsonAsync("api/auth/login", new LoginRequest { Email = email, Password = password });
        resp.EnsureSuccessStatusCode();
        var auth = (await resp.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return (client, auth);
    }

    public async Task<(int CategoryId, int LocationId)> LookupsAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return ((await db.Categories.FirstAsync()).Id, (await db.Locations.FirstAsync()).Id);
    }

    public async Task<ItemDto> CreateItemAsync(HttpClient client, ItemType type, string title = "Black backpack",
        string? contactInfo = "0240000000")
    {
        var (categoryId, locationId) = await LookupsAsync();
        var resp = await client.PostAsJsonAsync("api/items", new CreateItemRequest
        {
            Title = title,
            Description = "Test item",
            Type = type,
            CategoryId = categoryId,
            LocationId = locationId,
            DateOccurred = DateTime.UtcNow.Date,
            VerificationQuestion = type == ItemType.Found ? "What colour is the zip?" : null,
            ContactInfo = contactInfo
        });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<ItemDto>())!;
    }
}
