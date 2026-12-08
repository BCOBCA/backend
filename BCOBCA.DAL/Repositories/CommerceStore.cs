using System.Data;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace BCOBCA.DAL.Repositories;

public sealed class CommerceStore(ApplicationDbContext db) : ICommerceStore
{
    public bool HasTransaction => db.Database.CurrentTransaction is not null;
    public DbSet<T> Set<T>() where T : class => db.Set<T>();
    public Task ReloadAsync<T>(T entity,CancellationToken cancellationToken = default) where T:class
    {
        var entry=db.Entry(entity);
        if(entry.State!=EntityState.Unchanged)throw new InvalidOperationException("Cannot reload an entity with unsaved changes.");
        return entry.ReloadAsync(cancellationToken);
    }
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if(!FinancePeriodGuard.HasWrites(db))return await db.SaveChangesAsync(cancellationToken);
        if(HasTransaction){await FinancePeriodGuard.ValidateAsync(db,cancellationToken);return await db.SaveChangesAsync(cancellationToken);}
        await using var tx=await BeginTransactionAsync(cancellationToken);
        await FinancePeriodGuard.ValidateAsync(db,cancellationToken);var count=await db.SaveChangesAsync(cancellationToken);await tx.CommitAsync(cancellationToken);return count;
    }
    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
        => db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
    public Task<IDbContextTransaction> BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken)
        => db.Database.BeginTransactionAsync(isolationLevel, cancellationToken);
}
