using TransportManager.Api.Infrastructure;

namespace TransportManager.Api.Tests.Infrastructure;

public sealed class SqliteDatabaseFileTests
{
    [Fact]
    public void Relative_data_source_resolves_against_the_given_current_directory()
    {
        var baseDirectory = Path.Combine(Path.GetTempPath(), $"tm-resolve-{Guid.NewGuid():N}");

        var resolved = SqliteDatabaseFile.Resolve(
            "Data Source=podaci/transport-manager.db;Default Timeout=5",
            baseDirectory);

        Assert.Equal(
            Path.GetFullPath(Path.Combine(baseDirectory, "podaci", "transport-manager.db")),
            resolved);
        Assert.False(Directory.Exists(baseDirectory));
    }

    [Fact]
    public void Absolute_data_source_ignores_the_current_directory()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "apsolutna.db");

        Assert.Equal(
            Path.GetFullPath(absolute),
            SqliteDatabaseFile.Resolve($"Data Source={absolute}", Path.Combine(Path.GetTempPath(), "drugi")));
    }

    [Fact]
    public void Default_connection_string_resolves_to_the_current_directory()
    {
        var baseDirectory = Path.GetTempPath();

        Assert.Equal(
            Path.Combine(Path.GetFullPath(baseDirectory), "transport-manager.db"),
            SqliteDatabaseFile.Resolve("Data Source=transport-manager.db;Default Timeout=5", baseDirectory));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Default Timeout=5")]
    [InlineData("Data Source=:memory:")]
    [InlineData("Data Source=baza;Mode=Memory")]
    [InlineData("Data Source=file:baza.db")]
    [InlineData("Data Source=|DataDirectory|baza.db")]
    [InlineData("Nepoznat Kljuc=1")]
    public void Data_source_that_is_not_a_plain_file_path_is_unsupported(string connectionString)
    {
        Assert.Null(SqliteDatabaseFile.Resolve(connectionString, Path.GetTempPath()));
    }
}
