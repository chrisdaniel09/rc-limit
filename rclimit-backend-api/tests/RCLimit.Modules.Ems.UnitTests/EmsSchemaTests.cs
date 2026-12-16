using Microsoft.EntityFrameworkCore;
using RCLimit.Modules.Ems.Infrastructure.Persistence;

namespace RCLimit.Modules.Ems.UnitTests;

// The EMS module owns the ems schema, and nothing else.
public class EmsSchemaTests
{
    private static EmsDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<EmsDbContext>().UseNpgsql("Host=unused").Options);

    [Fact]
    public void Every_ems_table_is_in_the_ems_schema()
    {
        using var db = CreateContext();

        var outside = db.Model.GetEntityTypes()
            .Where(e => e.GetTableName() is not null && e.GetSchema() != EmsDbContext.Schema)
            .Select(e => $"{e.GetSchema() ?? "(default)"}.{e.GetTableName()}")
            .ToList();

        Assert.Empty(outside);
    }

    [Fact]
    public void Foreign_keys_stay_inside_the_ems_schema()
    {
        using var db = CreateContext();

        var crossing = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Where(fk => fk.PrincipalEntityType.GetSchema() != EmsDbContext.Schema)
            .Select(fk => $"{fk.DeclaringEntityType.GetTableName()} -> {fk.PrincipalEntityType.GetTableName()}")
            .ToList();

        Assert.Empty(crossing);
    }
}
