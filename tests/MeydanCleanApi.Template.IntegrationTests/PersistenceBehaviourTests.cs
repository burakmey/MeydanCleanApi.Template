using MeydanCleanApi.Template.Domain.Entities.Files;
using MeydanCleanApi.Template.Domain.Enums;
using MeydanCleanApi.Template.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MeydanCleanApi.Template.IntegrationTests;

/// <summary>
/// The behaviour EF Core adds on top of the mappings, checked against a real PostgreSQL.
/// </summary>
/// <remarks>
/// These need the real provider. An in-memory one applies neither the global query filter the same
/// way nor the SQL generation that turns a mapping mistake into a server error, and every storage
/// defect this template has had showed up only against PostgreSQL.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class PersistenceBehaviourTests(ApiFactory factory)
{
    // The timestamps are written by an override of SaveChanges rather than by the caller, so a row
    // saved through any path carries them. Forgetting to set them by hand was the point of doing it
    // centrally, and this is what proves it still happens.
    [Fact]
    public async Task SavingANewRow_StampsCreatedAndUpdated()
    {
        using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var file = NewFile();
        context.FileEntities.Add(file);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        file.CreatedAt.ShouldNotBe(default);
        file.UpdatedAt.ShouldNotBe(default);
        file.CreatedAt.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public async Task ChangingARow_MovesUpdatedButLeavesCreatedAlone()
    {
        using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var file = NewFile();
        context.FileEntities.Add(file);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var created = file.CreatedAt;
        var firstUpdate = file.UpdatedAt;

        file.OriginalFileName = "renamed.png";
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        file.CreatedAt.ShouldBe(created);
        file.UpdatedAt.ShouldBeGreaterThanOrEqualTo(firstUpdate);
    }

    // A deactivated row stays in the table and disappears from every ordinary read. That is the whole
    // point of the global query filter, and it is easy to lose: the filter is applied by a loop over
    // the model rather than written on each mapping, so nothing in a new mapping mentions it.
    //
    // A culture is the subject because it is soft-deletable in every variant of this template, the
    // sample feature included or not. The row is put back in a finally, since the tests in this
    // collection share one database.
    [Fact]
    public async Task ADeactivatedRow_DisappearsFromOrdinaryReads()
    {
        using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var culture = await context.SupportedCultures.FirstAsync(TestContext.Current.CancellationToken);
        culture.IsActive = false;
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        try
        {
            var visible = await context.SupportedCultures
                .AnyAsync(candidate => candidate.Id == culture.Id, TestContext.Current.CancellationToken);

            visible.ShouldBeFalse();

            // Still there, which is what makes it a soft delete rather than a delete.
            var stillStored = await context.SupportedCultures
                .IgnoreQueryFilters()
                .AnyAsync(candidate => candidate.Id == culture.Id, TestContext.Current.CancellationToken);

            stillStored.ShouldBeTrue();
        }
        finally
        {
            culture.IsActive = true;
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }

    // FileEntity exposes StoredFileName and Extension as getters over Path, and an attachment row
    // exposes Id as an alias of FileEntityId. EF Core maps any property it can both read and write,
    // so an alias that gained a setter, or a getter that stopped being computed, would quietly add a
    // column holding a second copy of a value that already exists. Only the real table shows that.
    [Theory]
    [InlineData("FileEntities", "StoredFileName")]
    [InlineData("FileEntities", "Extension")]
    //#if (IncludeSamples)
    [InlineData("SampleProductFiles", "Id")]
    //#endif
    public async Task ADerivedProperty_GetsNoColumnOfItsOwn(string table, string column)
    {
        var columns = await ColumnsOf(table);

        // Guards the test itself: an empty list would make the assertion below pass for free.
        columns.ShouldNotBeEmpty();
        columns.ShouldNotContain(column);
    }

    // The link row is keyed by the pair, not by a surrogate. A key that quietly became single-column
    // would let one account hold the same provider twice.
    [Fact]
    public async Task TheUserToProviderLink_IsKeyedByThePair()
    {
        var key = await PrimaryKeyOf("UserAuthProviders");

        key.ShouldBe(["UserId", "AuthProviderId"], ignoreOrder: true);
    }

    private Task<List<string>> ColumnsOf(string table) => ReadStrings(
        "SELECT column_name FROM information_schema.columns WHERE table_name = @table",
        table);

    private Task<List<string>> PrimaryKeyOf(string table) => ReadStrings(
        """
        SELECT usage.column_name
        FROM information_schema.key_column_usage AS usage
        JOIN information_schema.table_constraints AS constraints
          ON constraints.constraint_name = usage.constraint_name
        WHERE constraints.constraint_type = 'PRIMARY KEY' AND usage.table_name = @table
        """,
        table);

    // Reads one column of text. The table name goes in as a parameter rather than pasted into the
    // SQL, so the shape stays right even though every caller here passes a literal.
    private async Task<List<string>> ReadStrings(string sql, string table)
    {
        using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await using var connection = new NpgsqlConnection(context.Database.GetConnectionString());
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("table", table);

        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private IServiceScope CreateScope() => factory.Services.CreateScope();

    private static FileEntity NewFile() => new()
    {
        Id = Guid.NewGuid(),
        FileStorageId = (int)FileStorageType.Local,
        FileStatusId = (int)FileStatusType.Pending,
        OriginalFileName = "audit.png",
        ContentType = "image/png",
        SizeInBytes = 12,
        Path = $"temp/{Guid.NewGuid():N}.png"
    };
}
