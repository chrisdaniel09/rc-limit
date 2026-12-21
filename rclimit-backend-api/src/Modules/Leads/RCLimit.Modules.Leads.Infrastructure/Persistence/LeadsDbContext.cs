using Microsoft.EntityFrameworkCore;
using RCLimit.Modules.Leads.Application.Abstractions;
using RCLimit.Modules.Leads.Domain.Entities;

namespace RCLimit.Modules.Leads.Infrastructure.Persistence;

public class LeadsDbContext : DbContext, ILeadsDbContext
{
    public LeadsDbContext(DbContextOptions<LeadsDbContext> options) : base(options) { }

    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<LeadVehicleDetail> LeadVehicleDetails => Set<LeadVehicleDetail>();
    public DbSet<LeadCheckLog> LeadCheckLogs => Set<LeadCheckLog>();
    public DbSet<ProductType> ProductTypes => Set<ProductType>();
    public DbSet<ActionExecution> ActionExecutions => Set<ActionExecution>();
    public DbSet<LeadCustomer> LeadCustomers => Set<LeadCustomer>();
    public DbSet<LeadComment> LeadComments => Set<LeadComment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LeadsDbContext).Assembly);
    }

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        if (!Database.IsRelational())
        {
            await action(cancellationToken);
            return;
        }

        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await action(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public void ClearChangeTracker() => ChangeTracker.Clear();
}
