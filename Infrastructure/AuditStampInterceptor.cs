using AshPro.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AshPro.Api.Infrastructure
{
    /// <summary>Stamps created/updated metadata so services never repeat the bookkeeping.</summary>
    public sealed class AuditStampInterceptor : SaveChangesInterceptor
    {
        private readonly IUserContext _user;
        private readonly TimeProvider _clock;

        public AuditStampInterceptor(IUserContext user, TimeProvider clock)
        {
            _user = user;
            _clock = clock;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Stamp(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            Stamp(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        private void Stamp(DbContext? context)
        {
            if (context == null) return;
            var now = _clock.UtcNow();

            foreach (var entry in context.ChangeTracker.Entries<ICreationAudited>().Where(e => e.State == EntityState.Added))
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.CreatedBy ??= _user.UserId;
            }

            foreach (var entry in context.ChangeTracker.Entries<IModificationAudited>().Where(e => e.State == EntityState.Modified))
            {
                entry.Entity.UpdatedAt = now;
                entry.Entity.UpdatedBy = _user.UserId;
            }
        }
    }
}
