using Microsoft.EntityFrameworkCore;

namespace RedeAbrigo.Services
{
    internal static class ChangeTrackerCleanup
    {
        public static void DiscardUnsaved(DbContext context)
        {
            foreach (var entry in context.ChangeTracker.Entries().ToList())
            {
                if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                    entry.State = EntityState.Detached;
            }
        }
    }
}
