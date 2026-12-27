using Accord.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class DemoMutationLock(DemoDbContext db)
{
    public virtual async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginMutationAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // Serialize graph validation and writes across API instances.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(617238201)", cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
