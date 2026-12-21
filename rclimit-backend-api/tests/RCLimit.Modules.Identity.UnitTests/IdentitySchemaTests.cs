using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking.Internal;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Update;
using RCLimit.Modules.Identity.Domain.Entities;
using RCLimit.Modules.Identity.Infrastructure.Persistence;

namespace RCLimit.Modules.Identity.UnitTests;

public class IdentitySchemaTests
{
    private const string Schema = "auth";

    private static IdentityDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<IdentityDbContext>().UseNpgsql("Host=unused").Options);

    [Fact]
    public void Every_identity_table_is_in_the_auth_schema()
    {
        using var db = CreateContext();

        var outside = db.Model.GetEntityTypes()
            .Where(e => e.GetTableName() is not null && e.GetSchema() != Schema)
            .Select(e => $"{e.GetSchema() ?? "(default)"}.{e.GetTableName()}")
            .ToList();

        Assert.Empty(outside);
    }

    [Fact]
    public void Foreign_keys_stay_inside_the_auth_schema()
    {
        using var db = CreateContext();

        var crossing = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Where(fk => fk.PrincipalEntityType.GetSchema() != Schema)
            .Select(fk => $"{fk.DeclaringEntityType.GetTableName()} -> {fk.PrincipalEntityType.GetTableName()}")
            .ToList();

        Assert.Empty(crossing);
    }

    [Fact]
    public void Creating_user_with_roles_inserts_users_before_user_roles()
    {
        using var db = CreateContext();

        var user = User.Create(
            Guid.NewGuid(),
            "test@example.com",
            "Test User",
            null,
            "hash",
            "salt");

        db.Users.Add(user);
        db.UserRoles.Add(new UserRole
        {
            UserId = user.UserId,
            RoleId = Guid.NewGuid()
        });

#pragma warning disable EF1001
        var stateManager = db.GetService<IStateManager>();
        var batchPreparer = db.GetService<ICommandBatchPreparer>();
        var entries = stateManager.GetEntriesToSave(cascadeChanges: true);
        var tableOrder = batchPreparer
            .BatchCommands(entries, db.GetService<IUpdateAdapterFactory>().Create())
            .SelectMany(batch => batch.ModificationCommands)
            .Select(command => command.TableName)
            .ToList();
#pragma warning restore EF1001

        Assert.Equal(["users", "user_roles"], tableOrder);
    }
}
