using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;

namespace BCOBCA.DAL.Interfaces;

// EF queries stay composable without a generic CRUD repository abstraction.
public interface ICommerceStore
{
    bool HasTransaction { get; }
    DbSet<T> Set<T>() where T : class;
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task ReloadAsync<T>(T entity,CancellationToken cancellationToken = default) where T:class;
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken);
    Task<IDbContextTransaction> BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken);
}
