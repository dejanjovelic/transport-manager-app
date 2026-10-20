using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.LocalCommands;

namespace TransportManager.Api.Tests.Infrastructure;

internal sealed class FakeProcessElevation(bool isElevated) : IProcessElevation
{
    public int CheckCount { get; private set; }

    public bool IsElevated()
    {
        CheckCount++;
        return isElevated;
    }
}

internal sealed class FakeProcessIdentity : IProcessIdentity
{
    public const string AccountName = @"TESTDOMAIN\server-operator";

    public string GetAccountName() => AccountName;
}

/// <summary>
/// A scripted console. Reading beyond the script fails the test, so a test can prove that
/// the command did not ask again. <see cref="OnReadLine"/> and <see cref="OnReadSecret"/>
/// run before a value is returned, which lets a test change the database between the
/// account list and the recovery transaction.
/// </summary>
internal sealed class ScriptedLocalConsole(
    IEnumerable<string> lineValues,
    IEnumerable<string> secretValues) : ILocalConsole
{
    private readonly Queue<string> lines = new(lineValues);
    private readonly Queue<string> secrets = new(secretValues);

    public List<string> Output { get; } = [];

    public List<string> Errors { get; } = [];

    public int LineReadCount { get; private set; }

    public int SecretReadCount { get; private set; }

    public Func<Task>? OnReadLine { get; init; }

    public Func<int, Task>? OnReadSecret { get; init; }

    public string AllOutput => string.Join(Environment.NewLine, Output.Concat(Errors));

    public void Write(string value) => Output.Add(value);

    public void WriteLine(string value) => Output.Add(value);

    public void WriteErrorLine(string value) => Errors.Add(value);

    public string? ReadLine()
    {
        LineReadCount++;
        OnReadLine?.Invoke().GetAwaiter().GetResult();
        Assert.True(lines.Count > 0, "The command read a console line that the test did not script.");
        return lines.Dequeue();
    }

    public string ReadSecret()
    {
        SecretReadCount++;
        OnReadSecret?.Invoke(SecretReadCount).GetAwaiter().GetResult();
        Assert.True(secrets.Count > 0, "The command read a secret that the test did not script.");
        return secrets.Dequeue();
    }
}

internal sealed record AccountSnapshot(
    string Id,
    string? UserName,
    string FirstName,
    string LastName,
    string? Email,
    bool IsActive,
    bool MustChangePassword,
    DateTimeOffset? LockoutEnd,
    int AccessFailedCount,
    bool LockoutEnabled,
    string? PasswordHash,
    string? SecurityStamp,
    string Roles);

internal static class RecoveryTestData
{
    public const string OriginalPassword = "Originalna1!";
    public const string RecoveryPassword = "Oporavak7#Lozinka";

    public static async Task<ApplicationUser> SeedUserAsync(
        IServiceProvider services,
        string username,
        string[] roles,
        bool isActive = true,
        DateTimeOffset? lockoutEnd = null,
        int accessFailedCount = 0,
        bool mustChangePassword = false,
        string? email = null,
        bool lockoutEnabled = true)
    {
        await using var scope = services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
            }
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = username,
            FirstName = "Ime-" + username,
            LastName = "Prezime-" + username,
            Email = email,
            IsActive = isActive,
            MustChangePassword = mustChangePassword
        };
        Assert.True((await userManager.CreateAsync(user, OriginalPassword)).Succeeded);
        foreach (var role in roles)
        {
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        }

        // Written directly so that a test can create any lockout state, including one
        // Identity would only reach through failed sign-ins.
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await dbContext.Users.SingleAsync(candidate => candidate.Id == user.Id);
        stored.LockoutEnd = lockoutEnd;
        stored.AccessFailedCount = accessFailedCount;
        stored.LockoutEnabled = lockoutEnabled;
        await dbContext.SaveChangesAsync();
        return stored;
    }

    public static async Task<AccountSnapshot> SnapshotAsync(IServiceProvider services, string username)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await dbContext.Users.AsNoTracking()
            .SingleAsync(candidate => candidate.UserName == username);
        var roles = await (
                from userRole in dbContext.UserRoles
                join role in dbContext.Roles on userRole.RoleId equals role.Id
                where userRole.UserId == user.Id
                select role.Name)
            .ToListAsync();

        return new AccountSnapshot(
            user.Id,
            user.UserName,
            user.FirstName,
            user.LastName,
            user.Email,
            user.IsActive,
            user.MustChangePassword,
            user.LockoutEnd,
            user.AccessFailedCount,
            user.LockoutEnabled,
            user.PasswordHash,
            user.SecurityStamp,
            string.Join(",", roles.Order(StringComparer.Ordinal)));
    }

    public static async Task<int> CountAsync<TEntity>(IServiceProvider services)
        where TEntity : class
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Set<TEntity>()
            .CountAsync();
    }

    public static async Task<List<AuditEntry>> AuditEntriesAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .AuditEntries
            .AsNoTracking()
            .ToListAsync();
    }

    public static async Task<bool> CheckPasswordAsync(
        IServiceProvider services,
        string username,
        string password)
    {
        await using var scope = services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(username);
        Assert.NotNull(user);
        return await userManager.CheckPasswordAsync(user, password);
    }
}
