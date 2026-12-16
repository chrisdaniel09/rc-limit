using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.Modules.Ems.Application.Abstractions;
using RCLimit.Modules.Ems.Domain.Entities;

namespace RCLimit.Modules.Ems.Infrastructure.Persistence;

public class EmsDbContext(DbContextOptions<EmsDbContext> options) : DbContext(options), IEmsDbContext
{
    public const string Schema = "ems";

    public DbSet<EmployeeCodeSequence> EmployeeCodeSequences => Set<EmployeeCodeSequence>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<UserEmployeeMap> UserEmployeeMaps => Set<UserEmployeeMap>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(EmsDbContext).Assembly);
    }

    public async Task<string> AllocateNextEmployeeCodeAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var connection = Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
            await connection.OpenAsync(cancellationToken);

        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = """
                INSERT INTO ems.employee_code_sequences (tenant_id, next_value)
                VALUES (@tenantId, 2)
                ON CONFLICT (tenant_id)
                DO UPDATE SET next_value = ems.employee_code_sequences.next_value + 1
                RETURNING next_value - 1;
                """;

            var param = command.CreateParameter();
            param.ParameterName = "@tenantId";
            param.Value = tenantId;
            command.Parameters.Add(param);

            var result = await command.ExecuteScalarAsync(cancellationToken);
            var codeNumber = Convert.ToInt64(result, CultureInfo.InvariantCulture);
            return codeNumber.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            if (shouldClose)
                await connection.CloseAsync();
        }
    }

    public Task<int> AutoCloseOverdueForEmployeeAsync(Guid employeeId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return TimeEntries
            .Where(t => t.EmployeeId == employeeId && t.TimeOutAt == null && t.AutoCloseAt <= now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.TimeOutAt, t => t.AutoCloseAt)
                .SetProperty(t => t.CloseReason, TimeEntryCloseReasons.AutoDayEnd)
                .SetProperty(t => t.ClosedByUserId, (Guid?)null)
                .SetProperty(t => t.TimeOutIp, (string?)null),
                cancellationToken);
    }

    public Task<int> AutoCloseAllOverdueAsync(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return TimeEntries
            .Where(t => t.TimeOutAt == null && t.AutoCloseAt <= now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.TimeOutAt, t => t.AutoCloseAt)
                .SetProperty(t => t.CloseReason, TimeEntryCloseReasons.AutoDayEnd)
                .SetProperty(t => t.ClosedByUserId, (Guid?)null)
                .SetProperty(t => t.TimeOutIp, (string?)null),
                cancellationToken);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            if (string.Equals(pg.ConstraintName, "uq_time_entries_open", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("You are already clocked in.", "ALREADY_CLOCKED_IN");

            if (string.Equals(pg.ConstraintName, "uq_user_employee_map_user", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("This user is already linked to an employee. Unlink them first.", "USER_ALREADY_LINKED");

            throw;
        }
    }
}
