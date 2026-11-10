using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class UserProfileEditTests
{
    private const string Password = "Privremena1!";
    private const string AdminUsername = "admin";
    private const string TargetUsername = "operater";

    private const string FirstNameMessage = "Ime je obavezno i može imati najviše 100 karaktera.";
    private const string LastNameMessage = "Prezime je obavezno i može imati najviše 100 karaktera.";
    private const string EmailMessage = "E-pošta nije u ispravnom formatu ili je duža od 256 karaktera.";
    private const string PhoneMessage = "Broj telefona može imati najviše 32 karaktera.";
    private const string StampMessage = "Verzija naloga je obavezna.";
    private const string ConflictMessage = "Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";
    private const string InactiveMessage = "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.";

    public enum RejectedWriter
    {
        Anonymous,
        RestrictedAdministrator,
        Operator
    }

    public enum OwnStampChange
    {
        FailedSignIn,
        SignOut,
        PasswordChange
    }

    [Fact]
    public async Task Valid_edit_returns_200_with_the_updated_user_and_a_new_stamp_and_stores_normalized_values()
    {
        await using var factory = await CreateFactoryAsync();
        var before = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, before.Id, new Dictionary<string, object?>
        {
            ["firstName"] = "  Marko  ",
            ["lastName"] = "\tMarković ",
            ["email"] = "  marko@firma.rs ",
            ["phoneNumber"] = "  064   123\t4567  ",
            ["concurrencyStamp"] = before.ConcurrencyStamp
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        var stored = await FindUserAsync(factory, TargetUsername);
        using var body = await ReadJsonAsync(response);
        var user = body.RootElement;
        Assert.Equal(before.Id, user.GetProperty("id").GetString());
        Assert.Equal(TargetUsername, user.GetProperty("username").GetString());
        Assert.Equal("Marko", user.GetProperty("firstName").GetString());
        Assert.Equal("Marković", user.GetProperty("lastName").GetString());
        Assert.Equal("marko@firma.rs", user.GetProperty("email").GetString());
        Assert.Equal("064 123 4567", user.GetProperty("phoneNumber").GetString());
        Assert.Equal(UserRoles.Operator, user.GetProperty("role").GetString());
        Assert.True(user.GetProperty("isActive").GetBoolean());
        Assert.False(user.TryGetProperty("securityStamp", out _));
        var newStamp = user.GetProperty("concurrencyStamp").GetString();
        Assert.NotEqual(before.ConcurrencyStamp, newStamp);
        Assert.Equal(stored.ConcurrencyStamp, newStamp);

        Assert.Equal("Marko", stored.FirstName);
        Assert.Equal("Marković", stored.LastName);
        Assert.Equal("marko@firma.rs", stored.Email);
        Assert.Equal("MARKO@FIRMA.RS", stored.NormalizedEmail);
        Assert.Equal("064 123 4567", stored.PhoneNumber);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("   ", " \t ")]
    public async Task Blank_email_and_phone_are_stored_as_null(string? email, string? phoneNumber)
    {
        await using var factory = await CreateFactoryAsync();
        var before = await FindUserAsync(factory, TargetUsername);
        Assert.NotNull(before.Email);
        Assert.NotNull(before.PhoneNumber);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, before.Id, Request(before, email: email, phoneNumber: phoneNumber));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await FindUserAsync(factory, TargetUsername);
        Assert.Null(stored.Email);
        Assert.Null(stored.PhoneNumber);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("email").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("phoneNumber").ValueKind);
    }

    [Fact]
    public async Task A_username_in_the_body_is_ignored_and_the_username_never_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var before = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var request = Request(before, firstName: "Novo");
        request["username"] = "drugo.ime";
        request["userName"] = "trece.ime";

        var response = await PutProfileAsync(client, before.Id, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await FindUserAsync(factory, TargetUsername);
        Assert.Equal(TargetUsername, stored.UserName);
        Assert.Equal(before.NormalizedUserName, stored.NormalizedUserName);
        Assert.Equal("Novo", stored.FirstName);
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await userManager.FindByNameAsync("drugo.ime"));
        Assert.Null(await userManager.FindByNameAsync("trece.ime"));
    }

    [Theory]
    [InlineData(OwnStampChange.FailedSignIn)]
    [InlineData(OwnStampChange.SignOut)]
    [InlineData(OwnStampChange.PasswordChange)]
    public async Task A_stamp_changed_by_the_users_own_action_returns_409_and_writes_nothing(OwnStampChange change)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        var readStamp = await ReadStampAsync(client, target.Id);

        using (var userClient = factory.CreateHttpsClient())
        {
            switch (change)
            {
                case OwnStampChange.FailedSignIn:
                    Assert.Equal(
                        HttpStatusCode.Unauthorized,
                        (await TrySignInAsync(userClient, TargetUsername, "PogresnaLozinka1!")).StatusCode);
                    break;
                case OwnStampChange.SignOut:
                    await SignInAsync(userClient, TargetUsername);
                    Assert.Equal(
                        HttpStatusCode.NoContent,
                        (await PostWithTokenAsync(userClient, "/api/auth/sign-out", null)).StatusCode);
                    break;
                case OwnStampChange.PasswordChange:
                    await SignInAsync(userClient, TargetUsername);
                    Assert.Equal(
                        HttpStatusCode.NoContent,
                        (await PostWithTokenAsync(userClient, "/api/auth/password-change", new PasswordChangeRequestDto
                        {
                            CurrentPassword = Password,
                            NewPassword = "NovaLozinka2#",
                            ConfirmNewPassword = "NovaLozinka2#"
                        })).StatusCode);
                    break;
            }
        }

        var changed = await FindUserAsync(factory, TargetUsername);
        Assert.NotEqual(readStamp, changed.ConcurrencyStamp);

        var response = await PutProfileAsync(client, target.Id, Request(target, readStamp, firstName: "Novo"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_VERSION_CONFLICT", ConflictMessage);
        await AssertProfileUnchangedAsync(factory, changed);
    }

    [Fact]
    public async Task The_sent_stamp_is_compared_when_the_stored_stamp_changed_between_read_and_save()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        var readStamp = await ReadStampAsync(client, target.Id);
        // Only the stamp changes: the request's values would otherwise be a valid edit.
        await UpdateStoredUserAsync(factory, TargetUsername, user => user.ConcurrencyStamp = Guid.NewGuid().ToString());
        var changed = await FindUserAsync(factory, TargetUsername);

        var response = await PutProfileAsync(client, target.Id, Request(target, readStamp, lastName: "Drugačije"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "USER_VERSION_CONFLICT", ConflictMessage);
        await AssertProfileUnchangedAsync(factory, changed);
    }

    [Fact]
    public async Task A_stale_request_with_the_same_values_returns_409_not_a_no_op()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);

        var response = await PutProfileAsync(client, target.Id, Request(target, Guid.NewGuid().ToString()));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "USER_VERSION_CONFLICT", ConflictMessage);
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Fact]
    public async Task Unknown_id_returns_user_not_found_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);

        var response = await PutProfileAsync(client, Guid.NewGuid().ToString(), Request(target, Guid.NewGuid().ToString()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_NOT_FOUND", "Korisnik nije pronađen.");
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Deactivated_account_with_a_current_stamp_returns_account_inactive_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        await UpdateStoredUserAsync(factory, TargetUsername, user => user.IsActive = false);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, target.Id, Request(target, firstName: "Novo"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "ACCOUNT_INACTIVE", InactiveMessage);
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Fact]
    public async Task Deactivated_account_with_a_stale_stamp_returns_409_first()
    {
        await using var factory = await CreateFactoryAsync();
        await UpdateStoredUserAsync(factory, TargetUsername, user => user.IsActive = false);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, target.Id, Request(target, Guid.NewGuid().ToString(), firstName: "Novo"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "USER_VERSION_CONFLICT", ConflictMessage);
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Fact]
    public async Task An_administrator_can_edit_their_own_profile_and_keeps_their_session()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var admin = await FindUserAsync(factory, AdminUsername);

        var response = await PutProfileAsync(client, admin.Id, Request(admin, firstName: "Administrator", email: "admin@firma.rs"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await FindUserAsync(factory, AdminUsername);
        Assert.Equal("Administrator", stored.FirstName);
        Assert.Equal("admin@firma.rs", stored.Email);
        Assert.Equal(admin.SecurityStamp, stored.SecurityStamp);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/users/{admin.Id}")).StatusCode);
    }

    [Fact]
    public async Task Saving_the_same_values_with_a_current_stamp_returns_200_without_a_write_or_an_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        // The same values after normalization: surrounding and repeated whitespace only.
        var response = await PutProfileAsync(client, target.Id, new Dictionary<string, object?>
        {
            ["firstName"] = " " + target.FirstName + " ",
            ["lastName"] = target.LastName + "\t",
            ["email"] = "  " + target.Email,
            ["phoneNumber"] = target.PhoneNumber!.Replace(" ", "   ", StringComparison.Ordinal),
            ["concurrencyStamp"] = target.ConcurrencyStamp
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(target.ConcurrencyStamp, body.RootElement.GetProperty("concurrencyStamp").GetString());
        await AssertProfileUnchangedAsync(factory, target);
        Assert.DoesNotContain(
            factory.LoggerProvider.Entries,
            entry => entry.Contains("profile updated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Saving_blank_contact_details_that_are_already_null_is_a_no_op()
    {
        await using var factory = await CreateFactoryAsync();
        await UpdateStoredUserAsync(factory, TargetUsername, user =>
        {
            user.Email = null;
            user.PhoneNumber = null;
        });
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, target.Id, Request(target, email: "  ", phoneNumber: ""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Fact]
    public async Task A_change_adds_exactly_one_audit_entry_with_only_the_changed_field()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        var admin = await FindUserAsync(factory, AdminUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, target.Id, Request(target, lastName: "Novaković"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(admin.Id, entry.ActorUserId);
        Assert.Equal(AdminUsername, entry.ActorName);
        Assert.Equal(AuditOperations.UserProfileUpdated, entry.Operation);
        Assert.Equal(AuditEntityTypes.User, entry.EntityType);
        Assert.Equal(target.Id, entry.EntityId);
        Assert.Equal(TargetUsername, entry.EntityKey);
        using var changes = JsonDocument.Parse(entry.Changes);
        var field = Assert.Single(changes.RootElement.EnumerateObject());
        Assert.Equal("LastName", field.Name);
        Assert.Equal(target.LastName, field.Value.GetProperty("Old").GetString());
        Assert.Equal("Novaković", field.Value.GetProperty("New").GetString());
        Assert.Equal(2, field.Value.EnumerateObject().Count());
    }

    [Fact]
    public async Task Changing_every_field_records_each_old_and_new_value_including_contact_details()
    {
        await using var factory = await CreateFactoryAsync();
        await UpdateStoredUserAsync(factory, TargetUsername, user => user.PhoneNumber = null);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, target.Id, Request(
            target,
            firstName: "Đorđe",
            lastName: "Šćekić",
            email: null,
            phoneNumber: "011 222 333"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        using var changes = JsonDocument.Parse(entry.Changes);
        var root = changes.RootElement;
        Assert.Equal(
            ["Email", "FirstName", "LastName", "PhoneNumber"],
            root.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
        AssertChange(root, "FirstName", target.FirstName, "Đorđe");
        AssertChange(root, "LastName", target.LastName, "Šćekić");
        AssertChange(root, "Email", target.Email, null);
        AssertChange(root, "PhoneNumber", null, "011 222 333");
        Assert.DoesNotContain(target.SecurityStamp!, entry.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain(target.ConcurrencyStamp!, entry.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_edited_users_existing_session_stays_valid()
    {
        await using var factory = await CreateFactoryAsync();
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, target.Id, Request(
            target,
            firstName: "Novo",
            lastName: "Ime",
            email: "novo@firma.rs",
            phoneNumber: "011 999"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await FindUserAsync(factory, TargetUsername);
        Assert.Equal(target.SecurityStamp, stored.SecurityStamp);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await userClient.GetAsync("/api/application/access")).StatusCode);
    }

    [Fact]
    public async Task Every_invalid_field_is_reported_at_once_under_its_camel_case_key_with_its_serbian_message()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, target.Id, new Dictionary<string, object?>
        {
            ["firstName"] = new string('a', 101),
            ["lastName"] = " ",
            ["email"] = "ana@firma",
            ["phoneNumber"] = new string('1', 33),
            ["concurrencyStamp"] = "  "
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["concurrencyStamp", "email", "firstName", "lastName", "phoneNumber"], errors.Keys.ToArray());
        Assert.Equal([StampMessage], errors["concurrencyStamp"]);
        Assert.Equal([EmailMessage], errors["email"]);
        Assert.Equal([FirstNameMessage], errors["firstName"]);
        Assert.Equal([LastNameMessage], errors["lastName"]);
        Assert.Equal([PhoneMessage], errors["phoneNumber"]);
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Fact]
    public async Task Missing_fields_report_only_their_required_message()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutProfileAsync(client, target.Id, new Dictionary<string, object?>());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["concurrencyStamp", "firstName", "lastName"], errors.Keys.ToArray());
        Assert.Equal([StampMessage], errors["concurrencyStamp"]);
        Assert.Equal([FirstNameMessage], errors["firstName"]);
        Assert.Equal([LastNameMessage], errors["lastName"]);
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Theory]
    [InlineData("firstName", 100, true)]
    [InlineData("firstName", 101, false)]
    [InlineData("lastName", 100, true)]
    [InlineData("lastName", 101, false)]
    [InlineData("email", 256, true)]
    [InlineData("email", 257, false)]
    [InlineData("phoneNumber", 32, true)]
    [InlineData("phoneNumber", 33, false)]
    public async Task Length_limits_hold_at_their_exact_boundaries(string field, int length, bool accepted)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var request = Request(target);
        request[field] = field switch
        {
            // Surrounding whitespace does not count; an email keeps a valid shape at every length.
            "email" => " " + new string('a', length - "@firma.rs".Length) + "@firma.rs ",
            // Inner runs collapse to one space, so the stored length is what is checked.
            "phoneNumber" => "  " + new string('1', length - 2) + "   " + "1" + "  ",
            _ => "  " + new string('ž', length) + " "
        };

        var response = await PutProfileAsync(client, target.Id, request);

        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
        if (!accepted)
        {
            Assert.Equal([field], (await ReadValidationErrorsAsync(response)).Keys.ToArray());
        }
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var missing = await PutProfileAsync(client, target.Id, Request(target, firstName: "Novo"), includeToken: false);
        var invalid = await PutProfileAsync(client, target.Id, Request(target, firstName: "Novo"), token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Theory]
    [InlineData(RejectedWriter.Anonymous, HttpStatusCode.Unauthorized)]
    [InlineData(RejectedWriter.RestrictedAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedWriter.Operator, HttpStatusCode.Forbidden)]
    public async Task Edit_is_rejected_by_the_administrator_policy(RejectedWriter writer, HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "ogranicen", [UserRoles.Administrator], mustChangePassword: true);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = factory.CreateHttpsClient();
        switch (writer)
        {
            case RejectedWriter.RestrictedAdministrator:
                await SignInAsync(client, "ogranicen");
                break;
            case RejectedWriter.Operator:
                await SignInAsync(client, TargetUsername);
                break;
        }

        var response = await PutProfileAsync(client, target.Id, Request(target, firstName: "Novo"));

        Assert.Equal(expected, response.StatusCode);
        AssertNoStore(response);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        var stored = await FindUserAsync(factory, TargetUsername);
        Assert.Equal(target.FirstName, stored.FirstName);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Deactivated_acting_administrator_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        // Written directly: the security stamp stays the same, so only the in-transaction
        // re-check can notice the deactivation.
        await UpdateStoredUserAsync(factory, AdminUsername, user => user.IsActive = false);

        var response = await PutProfileAsync(client, target.Id, Request(target, firstName: "Novo"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Fact]
    public async Task Acting_administrator_with_a_changed_security_stamp_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByNameAsync(AdminUsername);
            Assert.True((await userManager.UpdateSecurityStampAsync(admin!)).Succeeded);
        }

        var response = await PutProfileAsync(client, target.Id, Request(target, firstName: "Novo"), token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Fact]
    public async Task Demoted_acting_administrator_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        await ChangeRolesAsync(factory, AdminUsername, add: UserRoles.Operator, remove: UserRoles.Administrator);

        var response = await PutProfileAsync(client, target.Id, Request(target, firstName: "Novo"), token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertProfileUnchangedAsync(factory, target);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PutProfileAsync(client, target.Id, Request(target, firstName: "Novo"), token);
            await ExecuteAsync(writeLock, "ROLLBACK;");
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(
            response,
            "DATABASE_BUSY",
            "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry.Contains("UserProfileUpdateTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertProfileUnchangedAsync(factory, target);
    }

    private static Dictionary<string, object?> Request(
        ApplicationUser user,
        string? concurrencyStamp = null,
        string? firstName = null,
        string? lastName = null,
        Optional<string?> email = default,
        Optional<string?> phoneNumber = default) => new()
        {
            ["firstName"] = firstName ?? user.FirstName,
            ["lastName"] = lastName ?? user.LastName,
            ["email"] = email.HasValue ? email.Value : user.Email,
            ["phoneNumber"] = phoneNumber.HasValue ? phoneNumber.Value : user.PhoneNumber,
            ["concurrencyStamp"] = concurrencyStamp ?? user.ConcurrencyStamp
        };

    /// <summary>Distinguishes "not given" from an explicit null for the optional contact fields.</summary>
    private readonly struct Optional<T>(T value)
    {
        public bool HasValue { get; } = true;

        public T Value { get; } = value;

        public static implicit operator Optional<T>(T value) => new(value);
    }

    private static void AssertChange(JsonElement root, string field, string? old, string? @new)
    {
        var change = root.GetProperty(field);
        Assert.Equal(old, change.GetProperty("Old").GetString());
        Assert.Equal(@new, change.GetProperty("New").GetString());
    }

    /// <summary>The stored profile and stamp equal <paramref name="expected"/>, and nothing was audited.</summary>
    private static async Task AssertProfileUnchangedAsync(AuthenticationWebApplicationFactory factory, ApplicationUser expected)
    {
        var stored = await FindUserAsync(factory, expected.UserName!);
        Assert.Equal(expected.FirstName, stored.FirstName);
        Assert.Equal(expected.LastName, stored.LastName);
        Assert.Equal(expected.Email, stored.Email);
        Assert.Equal(expected.PhoneNumber, stored.PhoneNumber);
        Assert.Equal(expected.ConcurrencyStamp, stored.ConcurrencyStamp);
        Assert.Equal(expected.SecurityStamp, stored.SecurityStamp);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<string> ReadStampAsync(HttpClient client, string id)
    {
        var response = await client.GetAsync($"/api/users/{id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("concurrencyStamp").GetString()!;
    }

    private static async Task AssertApiErrorAsync(HttpResponseMessage response, string code, string message)
    {
        using var body = await ReadJsonAsync(response);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal(message, body.RootElement.GetProperty("message").GetString());
    }

    private static async Task<Dictionary<string, string[]>> ReadValidationErrorsAsync(HttpResponseMessage response)
    {
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("errors").EnumerateObject()
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .ToDictionary(
                property => property.Name,
                property => property.Value.EnumerateArray().Select(message => message.GetString()!).ToArray());
    }

    private static async Task<HttpResponseMessage> PutProfileAsync(
        HttpClient client,
        string id,
        Dictionary<string, object?> body,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{id}/profile")
        {
            Content = JsonContent.Create(body)
        };
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostWithTokenAsync(HttpClient client, string path, object? body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync(int busyTimeoutSeconds = 5)
    {
        var factory = new AuthenticationWebApplicationFactory(busyTimeoutSeconds: busyTimeoutSeconds);
        try
        {
            await factory.InitializeDatabaseAsync();
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                // The production seed normally creates the roles on start; they are ensured here
                // so that the tests do not depend on it.
                foreach (var role in new[] { UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer })
                {
                    if (!await roleManager.RoleExistsAsync(role))
                    {
                        Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
                    }
                }
            }

            await SeedUserAsync(factory, AdminUsername, [UserRoles.Administrator]);
            await SeedUserAsync(
                factory,
                TargetUsername,
                [UserRoles.Operator],
                email: "operater@firma.rs",
                phoneNumber: "064 111 222");
            return factory;
        }
        catch
        {
            // The caller never receives the factory, so a failed setup must not leave its database behind.
            await factory.DisposeAsync();
            throw;
        }
    }

    private static async Task SeedUserAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        string[] roles,
        bool isActive = true,
        bool mustChangePassword = false,
        string? email = null,
        string? phoneNumber = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = username,
            FirstName = "Ime",
            LastName = "Prezime-" + username,
            Email = email,
            PhoneNumber = phoneNumber,
            IsActive = isActive,
            MustChangePassword = mustChangePassword
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        foreach (var role in roles)
        {
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        }
    }

    private static async Task UpdateStoredUserAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        Action<ApplicationUser> update)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await dbContext.Users.SingleAsync(candidate => candidate.UserName == username);
        update(stored);
        await dbContext.SaveChangesAsync();
    }

    private static async Task ChangeRolesAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        string add,
        string remove)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(username);
        Assert.NotNull(user);
        Assert.True((await userManager.RemoveFromRoleAsync(user, remove)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, add)).Succeeded);
    }

    private static async Task<ApplicationUser> FindUserAsync(AuthenticationWebApplicationFactory factory, string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(username);
        Assert.NotNull(user);
        return user;
    }

    private static async Task<HttpClient> SignInAdministratorAsync(AuthenticationWebApplicationFactory factory)
    {
        var client = factory.CreateHttpsClient();
        await SignInAsync(client, AdminUsername);
        return client;
    }

    private static async Task SignInAsync(HttpClient client, string username, string password = Password) =>
        Assert.Equal(HttpStatusCode.OK, (await TrySignInAsync(client, username, password)).StatusCode);

    private static async Task<HttpResponseMessage> TrySignInAsync(HttpClient client, string username, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = username, Password = password })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task<string> GetTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        return token.RequestToken;
    }

    private static async Task<SqliteConnection> AcquireWriteLockAsync(string databasePath)
    {
        var connection = new SqliteConnection($"Data Source={databasePath};Default Timeout=0;Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(connection, "BEGIN IMMEDIATE;");
        return connection;
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static void AssertNoStore(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore, "Cache-Control must contain no-store.");
        Assert.Contains("no-cache", response.Headers.Pragma.Select(value => value.Name));
    }
}
