using Microsoft.EntityFrameworkCore;
using RedeAbrigo.Data;
using RedeAbrigo.Models;

namespace RedeAbrigo.Services
{
    public class SyncService
    {
        private readonly RedeAbrigoDbContext _context;

        public SyncService(RedeAbrigoDbContext context)
        {
            _context = context;
        }

        public async Task ProcessSyncQueueAsync()
        {
            var pendingItems = await _context.SyncQueues
                .Where(s => s.Status == SyncStatus.Pending || s.Status == SyncStatus.Failed)
                .OrderBy(s => s.CreatedAt)
                .ToListAsync();

            foreach (var item in pendingItems)
            {
                try
                {
                    // Simulação de envio para API Cloud
                    Console.WriteLine($"[Sync] Sincronizando {item.EntityName} (ID: {item.EntityId})...");
                    await Task.Delay(500); // Simulando latência de rede

                    // Sucesso na sincronização
                    item.Status = SyncStatus.Synced;
                    item.Attempts++;
                }
                catch (Exception ex)
                {
                    item.Status = SyncStatus.Failed;
                    item.Attempts++;
                    Console.WriteLine($"[Sync] Erro ao sincronizar {item.EntityId}: {ex.Message}");
                }
            }

            await _context.SaveChangesAsync();
        }
    }
}
