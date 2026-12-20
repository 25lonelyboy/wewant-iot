using Testcontainers.PostgreSql;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

public sealed class PostgresDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => this.container.GetConnectionString();

    public Task InitializeAsync() => this.container.StartAsync();

    public Task DisposeAsync() => this.container.DisposeAsync().AsTask();
}

[CollectionDefinition(Name)]
public sealed class AuthenticationDatabaseCollection : ICollectionFixture<PostgresDatabaseFixture>
{
    public const string Name = "authentication-database";
}
