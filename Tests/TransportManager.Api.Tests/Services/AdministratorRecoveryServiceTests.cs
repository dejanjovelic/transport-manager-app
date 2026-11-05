using System.Data.Common;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Infrastructure.Repositories;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

public sealed class AdministratorRecoveryServiceTests
{
    private const string Username = "administrator";
    private const string Actor = FakeProcessIdentity.AccountName;
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 9, 30, 0, TimeSpan.Zero);

    public enum StartState
    {
        LockedActive,
        Inactive,
        InactiveAndLocked,
        ActiveOneFailureBelowLockout,
        InactiveLockedWithLockoutDisabled
    }

    [Theory]
    [InlineData(StartState.LockedActive)]
    [InlineData(StartState.Inactive)]
    [InlineData(StartState.InactiveAndLocked)]
    [InlineData(StartState.ActiveOneFailureBelowLockout)]
    [InlineData(StartState.InactiveLockedWithLockoutDisabled)]
    public async Task Recovery_normalizes_every_start_state_to_the_same_account_state(StartState startState)
    {
        await using var environment = await CreateEnvironmentAsync();
        var threshold = environment.Services
            .GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout.MaxFailedAccessAttempts;
        var lockoutEnabled = startState != StartState.InactiveLockedWithLockoutDisabled;
        await RecoveryTestData.SeedUserAsync(
            environment.Services,
            Username,
            [UserRoles.Administrator],
            isActive: startState is StartState.LockedActive or StartState.ActiveOneFailureBelowLockout,
            lockoutEnd: startState is StartState.LockedActive
                or StartState.InactiveAndLocked
                or StartState.InactiveLockedWithLockoutDisabled
                ? Now.AddMinutes(10)
                : null,
            accessFailedCount: startState == StartState.ActiveOneFailureBelowLockout ? threshold - 1 : 3,
            email: "admin@example.com",
            lockoutEnabled: lockoutEnabled);
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);

        var result = await RecoverAsync(environment, RecoveryTestData.RecoveryPassword);

        Assert.Equal(AdministratorRecoveryResult.Succeeded, result);
        var after = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        Assert.True(after.IsActive);
        Assert.Null(after.LockoutEnd);
        Assert.Equal(0, after.AccessFailedCount);
        Assert.True(after.MustChangePassword);
        Assert.NotEqual(before.SecurityStamp, after.SecurityStamp);
        Assert.NotEqual(before.PasswordHash, after.PasswordHash);
        Assert.True(await RecoveryTestData.CheckPasswordAsync(
            environment.Services, Username, RecoveryTestData.RecoveryPassword));
        Assert.False(await RecoveryTestData.CheckPasswordAsync(
            environment.Services, Username, RecoveryTestData.OriginalPassword));

        // Fields recovery must never change.
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(before.UserName, after.UserName);
        Assert.Equal(before.FirstName, after.FirstName);
        Assert.Equal(before.LastName, after.LastName);
        Assert.Equal(before.Email, after.Email);
        Assert.Equal(before.Roles, after.Roles);
        Assert.Equal(lockoutEnabled, before.LockoutEnabled);
        Assert.Equal(lockoutEnabled, after.LockoutEnabled);
        Assert.Equal(1, await RecoveryTestData.CountAsync<ApplicationUser>(environment.Services));
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    [Fact]
    public async Task Successful_recovery_writes_exactly_one_complete_audit_entry()
    {
        await using var environment = await CreateEnvironmentAsync();
        var lockoutEnd = Now.AddMinutes(7);
        await RecoveryTestData.SeedUserAsync(
            environment.Services,
            Username,
            [UserRoles.Administrator],
            isActive: false,
            lockoutEnd: lockoutEnd,
            accessFailedCount: 2);
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);

        Assert.Equal(
            AdministratorRecoveryResult.Succeeded,
            await RecoverAsync(environment, RecoveryTestData.RecoveryPassword));

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.True(entry.Id > 0);
        Assert.Equal(Now.UtcDateTime, entry.OccurredAtUtc);
        Assert.Equal("LocalSystemOperation", entry.ActorType);
        Assert.Null(entry.ActorUserId);
        Assert.Equal(Actor, entry.ActorName);
        Assert.Equal("AdministratorRecovery", entry.Operation);
        Assert.Equal("User", entry.EntityType);
        Assert.Equal(before.Id, entry.EntityId);
        Assert.Equal(Username, entry.EntityKey);

        using var changes = JsonDocument.Parse(entry.Changes);
        var root = changes.RootElement;
        Assert.False(root.GetProperty("IsActive").GetProperty("Old").GetBoolean());
        Assert.True(root.GetProperty("IsActive").GetProperty("New").GetBoolean());
        Assert.True(root.GetProperty("LockedOut").GetProperty("Old").GetBoolean());
        Assert.False(root.GetProperty("LockedOut").GetProperty("New").GetBoolean());
        Assert.Equal(lockoutEnd, root.GetProperty("LockoutEnd").GetProperty("Old").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("LockoutEnd").GetProperty("New").ValueKind);
        Assert.Equal(2, root.GetProperty("AccessFailedCount").GetProperty("Old").GetInt32());
        Assert.Equal(0, root.GetProperty("AccessFailedCount").GetProperty("New").GetInt32());
        Assert.False(root.GetProperty("MustChangePassword").GetProperty("Old").GetBoolean());
        Assert.True(root.GetProperty("MustChangePassword").GetProperty("New").GetBoolean());
        Assert.True(root.GetProperty("PasswordReplaced").GetBoolean());
        Assert.True(root.GetProperty("SecurityStampRotated").GetBoolean());

        Assert.Contains(
            environment.LoggerProvider.Entries,
            log => log.Contains($"Administrator {before.Id} recovered", StringComparison.Ordinal)
                && log.Contains(Actor, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Audit_entry_and_logs_never_contain_passwords_hashes_or_security_stamps()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, Username, [UserRoles.Administrator]);
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);

        Assert.Equal(
            AdministratorRecoveryResult.Succeeded,
            await RecoverAsync(environment, RecoveryTestData.RecoveryPassword));
        // A rejected attempt is logged too and must not leak the submitted password.
        Assert.Equal(
            AdministratorRecoveryResult.PasswordPolicyRejected,
            await RecoverAsync(environment, "slabaLozinka"));

        var after = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        string[] secrets =
        [
            RecoveryTestData.RecoveryPassword,
            RecoveryTestData.OriginalPassword,
            "slabaLozinka",
            before.PasswordHash!,
            after.PasswordHash!,
            before.SecurityStamp!,
            after.SecurityStamp!
        ];
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        string?[] auditFields =
        [
            entry.ActorType, entry.ActorUserId, entry.ActorName, entry.Operation,
            entry.EntityType, entry.EntityId, entry.EntityKey, entry.Changes
        ];
        var logs = string.Join(Environment.NewLine, environment.LoggerProvider.Entries);

        foreach (var secret in secrets)
        {
            Assert.All(auditFields, field =>
                Assert.DoesNotContain(secret, field ?? string.Empty, StringComparison.Ordinal));
            Assert.DoesNotContain(secret, logs, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Policy_rejection_changes_nothing_and_writes_no_audit_entry()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1));
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);

        var result = await RecoverAsync(environment, "bezcifre!A");

        Assert.Equal(AdministratorRecoveryResult.PasswordPolicyRejected, result);
        Assert.Equal(before, await RecoveryTestData.SnapshotAsync(environment.Services, Username));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Contains(
            environment.LoggerProvider.Entries,
            log => log.Contains("with reason PasswordPolicyRejected", StringComparison.Ordinal)
                && log.Contains(Actor, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Failure_during_the_identity_writes_rolls_back_every_field_including_the_stamp()
    {
        var validator = new FailingUserValidator();
        await using var environment = await CreateEnvironmentAsync(services =>
            services.AddSingleton<IUserValidator<ApplicationUser>>(validator));
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1), accessFailedCount: 4);
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);

        // The first update (password removal, new stamp) is written inside the transaction;
        // the second (the new password) fails.
        validator.FailOnCall(2);
        var result = await RecoverAsync(environment, RecoveryTestData.RecoveryPassword);

        Assert.Equal(AdministratorRecoveryResult.PersistenceFailed, result);
        Assert.Equal(2, validator.Calls);
        Assert.Equal(before, await RecoveryTestData.SnapshotAsync(environment.Services, Username));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Null(environment.Services.GetRequiredService<AppDbContext>().Database.CurrentTransaction);
        Assert.Contains(
            environment.LoggerProvider.Entries,
            log => log.Contains("with reason PersistenceFailed", StringComparison.Ordinal)
                && log.Contains("InjectedFailure", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Failure_after_the_audit_entry_was_added_rolls_back_the_entry_and_every_field()
    {
        FailingCommitUnitOfWork? unitOfWork = null;
        await using var environment = await CreateEnvironmentAsync(services =>
            services.AddScoped<IUnitOfWork>(serviceProvider => unitOfWork = new FailingCommitUnitOfWork(
                serviceProvider.GetRequiredService<AppDbContext>())));
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1), accessFailedCount: 4);
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecoverAsync(environment, RecoveryTestData.RecoveryPassword));

        Assert.NotNull(unitOfWork);
        Assert.Equal(1, unitOfWork.AuditEntriesInTransactionAtFailedCommit);
        Assert.Equal(before, await RecoveryTestData.SnapshotAsync(environment.Services, Username));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
        Assert.Null(environment.Services.GetRequiredService<AppDbContext>().Database.CurrentTransaction);
    }

    [Theory]
    [InlineData("operater")]
    [InlineData("visestruki")]
    [InlineData("nepostojeci")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Ineligible_account_is_rejected_without_changes(string username)
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, Username, [UserRoles.Administrator]);
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator], isActive: false);
        await RecoveryTestData.SeedUserAsync(
            environment.Services, "visestruki", [UserRoles.Administrator, UserRoles.Operator], isActive: false);
        var snapshots = await SnapshotAllAsync(environment, Username, "operater", "visestruki");
        var service = environment.Services.GetRequiredService<IAdministratorRecoveryService>();

        Assert.False(await service.IsEligibleAsync(username));
        var result = (await service.RecoverAsync(
            new AdministratorRecoveryRequest(username, RecoveryTestData.RecoveryPassword, Actor))).Result;

        Assert.Equal(AdministratorRecoveryResult.NotEligible, result);
        Assert.Equal(snapshots, await SnapshotAllAsync(environment, Username, "operater", "visestruki"));
        Assert.Equal(3, await RecoveryTestData.CountAsync<ApplicationUser>(environment.Services));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    [Fact]
    public async Task Candidates_list_only_single_role_administrators_in_ordinal_order_with_status()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, "zeta", [UserRoles.Administrator]);
        await RecoveryTestData.SeedUserAsync(environment.Services, "Alfa", [UserRoles.Administrator], isActive: false);
        await RecoveryTestData.SeedUserAsync(
            environment.Services, "beta", [UserRoles.Administrator], lockoutEnd: Now.AddTicks(1));
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator]);
        await RecoveryTestData.SeedUserAsync(
            environment.Services, "visestruki", [UserRoles.Administrator, UserRoles.Viewer]);

        var candidates = await environment.Services
            .GetRequiredService<IAdministratorRecoveryService>()
            .GetCandidatesAsync();

        Assert.True(candidates.AnyAdministratorExists);
        Assert.Equal(
            [
                new RecoverableAdministrator("Alfa", false, false),
                new RecoverableAdministrator("beta", true, true),
                new RecoverableAdministrator("zeta", true, false)
            ],
            candidates.Eligible);
    }

    [Fact]
    public async Task Successful_recovery_reports_the_active_account_count_including_the_recovered_account()
    {
        await using var environment = await CreateEnvironmentAsync();
        await RecoveryTestData.SeedUserAsync(environment.Services, Username, [UserRoles.Administrator], isActive: false);
        await RecoveryTestData.SeedUserAsync(environment.Services, "operater", [UserRoles.Operator]);
        await RecoveryTestData.SeedUserAsync(environment.Services, "bezuloge", []);
        await RecoveryTestData.SeedUserAsync(environment.Services, "neaktivan", [UserRoles.Viewer], isActive: false);

        var outcome = await RecoverWithOutcomeAsync(environment, RecoveryTestData.RecoveryPassword);

        Assert.Equal(AdministratorRecoveryResult.Succeeded, outcome.Result);
        // The recovered administrator, the operator, and the account without a role.
        Assert.Equal(3, outcome.ActiveAccountCount);
    }

    [Fact]
    public async Task Failed_active_account_count_read_rolls_the_recovery_back()
    {
        var interceptor = new FailingActiveCountInterceptor();
        await using var environment = await CreateEnvironmentAsync(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptor)));
        await RecoveryTestData.SeedUserAsync(
            environment.Services, Username, [UserRoles.Administrator], isActive: false, lockoutEnd: Now.AddHours(1));
        var before = await RecoveryTestData.SnapshotAsync(environment.Services, Username);
        interceptor.Armed = true;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecoverAsync(environment, RecoveryTestData.RecoveryPassword));

        Assert.Equal(FailingActiveCountInterceptor.Message, exception.Message);
        Assert.Equal(1, interceptor.FailedCount);
        interceptor.Armed = false;
        Assert.Equal(before, await RecoveryTestData.SnapshotAsync(environment.Services, Username));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(environment.Services));
    }

    [Fact]
    public void Recovery_request_never_prints_the_temporary_password()
    {
        var request = new AdministratorRecoveryRequest(Username, RecoveryTestData.RecoveryPassword, Actor);

        var text = request.ToString();

        Assert.DoesNotContain(RecoveryTestData.RecoveryPassword, text, StringComparison.Ordinal);
        Assert.Contains("TemporaryPassword = ***", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Audit_repository_exposes_no_update_or_delete_operation()
    {
        var methods = typeof(IAuditEntryRepository).GetMethods().Select(method => method.Name);

        Assert.Equal(["Add"], methods);
    }

    private static Task<TestEnvironment> CreateEnvironmentAsync(
        Action<IServiceCollection>? configureServices = null) =>
        TestEnvironment.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<TimeProvider>(new MutableTimeProvider(Now));
            configureServices?.Invoke(services);
        });

    private static async Task<AdministratorRecoveryResult> RecoverAsync(
        TestEnvironment environment,
        string password) =>
        (await RecoverWithOutcomeAsync(environment, password)).Result;

    private static Task<AdministratorRecoveryOutcome> RecoverWithOutcomeAsync(
        TestEnvironment environment,
        string password) =>
        environment.Services
            .GetRequiredService<IAdministratorRecoveryService>()
            .RecoverAsync(new AdministratorRecoveryRequest(Username, password, Actor));

    private static async Task<List<AccountSnapshot>> SnapshotAllAsync(
        TestEnvironment environment,
        params string[] usernames)
    {
        var snapshots = new List<AccountSnapshot>();
        foreach (var username in usernames)
        {
            snapshots.Add(await RecoveryTestData.SnapshotAsync(environment.Services, username));
        }

        return snapshots;
    }

    private sealed class FailingUserValidator : IUserValidator<ApplicationUser>
    {
        private int failOnCall;

        public int Calls { get; private set; }

        public void FailOnCall(int call)
        {
            Calls = 0;
            failOnCall = call;
        }

        public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
        {
            if (failOnCall == 0)
            {
                return Task.FromResult(IdentityResult.Success);
            }

            Calls++;
            return Task.FromResult(Calls == failOnCall
                ? IdentityResult.Failed(new IdentityError { Code = "InjectedFailure", Description = "Injected" })
                : IdentityResult.Success);
        }
    }

    /// <summary>Fails the active-account count query while armed.</summary>
    private sealed class FailingActiveCountInterceptor : DbCommandInterceptor
    {
        public const string Message = "Injected active-account count failure.";

        public bool Armed { get; set; }

        public int FailedCount { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            FailIfActiveCount(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            FailIfActiveCount(command);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void FailIfActiveCount(DbCommand command)
        {
            if (Armed
                && command.CommandText.Contains("COUNT(*)", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("AspNetUsers", StringComparison.Ordinal))
            {
                FailedCount++;
                throw new InvalidOperationException(Message);
            }
        }
    }

    /// <summary>
    /// Delegates to the real unit of work but fails the commit, after recording how many
    /// audit entries the open transaction holds at that moment.
    /// </summary>
    private sealed class FailingCommitUnitOfWork(AppDbContext dbContext) : IUnitOfWork
    {
        private readonly UnitOfWork inner = new(dbContext);

        public int? AuditEntriesInTransactionAtFailedCommit { get; private set; }

        public Task<int> SaveAsync(CancellationToken cancellationToken = default) =>
            inner.SaveAsync(cancellationToken);

        public Task BeginTransactionAsync(CancellationToken cancellationToken = default) =>
            inner.BeginTransactionAsync(cancellationToken);

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            AuditEntriesInTransactionAtFailedCommit =
                await dbContext.AuditEntries.CountAsync(cancellationToken);
            throw new InvalidOperationException("Injected commit failure.");
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default) =>
            inner.RollbackAsync(cancellationToken);

        public void DiscardFailedAttempt() => inner.DiscardFailedAttempt();
    }
}
