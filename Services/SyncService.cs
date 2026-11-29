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

        public TimeSpan NetworkDelay { get; set; } = TimeSpan.FromMilliseconds(500);

        public bool TryEnqueue(string entityName, Guid entityId, OperationType operation, string payloadJson, string idempotencyKey, SyncChannel channel = SyncChannel.LocalHub, string deviceId = "local-tablet")
        {
            if (string.IsNullOrWhiteSpace(idempotencyKey))
                throw new ArgumentException("A fila offline exige uma chave de idempotência.", nameof(idempotencyKey));

            var alreadyTracked = _context.SyncQueues.Local.Any(item => item.IdempotencyKey == idempotencyKey);
            var alreadyStored = _context.SyncQueues.Any(item => item.IdempotencyKey == idempotencyKey);
            if (alreadyTracked || alreadyStored)
                return false;

            _context.SyncQueues.Add(new SyncQueue
            {
                Id = Guid.NewGuid(),
                EntityName = entityName,
                EntityId = entityId,
                OperationType = operation,
                PayloadJson = payloadJson,
                CreatedAt = DateTime.Now,
                Attempts = 0,
                Status = SyncStatus.Pending,
                IdempotencyKey = idempotencyKey,
                Channel = channel,
                DeviceId = deviceId
            });
            return true;
        }

        public async Task ProcessSyncQueueAsync()
        {
            var pendingItems = await _context.SyncQueues
                .Where(s => s.Status == SyncStatus.Pending || s.Status == SyncStatus.Failed)
                .OrderBy(s => s.CreatedAt)
                .ToListAsync();

            var delivered = await _context.SyncQueues
                .Where(s => s.Status == SyncStatus.Synced && s.IdempotencyKey != null)
                .Select(s => s.IdempotencyKey!)
                .ToListAsync();
            var deliveredKeys = new HashSet<string>(delivered);

            foreach (var item in pendingItems)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(item.IdempotencyKey) && !deliveredKeys.Add(item.IdempotencyKey))
                    {
                        item.Status = SyncStatus.Synced;
                        Console.WriteLine($"[Sync] Entrega repetida ignorada ({item.IdempotencyKey}).");
                        continue;
                    }

                    Console.WriteLine($"[Sync:{item.Channel}] Sincronizando {item.EntityName} (ID: {item.EntityId})...");
                    if (NetworkDelay > TimeSpan.Zero)
                        await Task.Delay(NetworkDelay);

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
