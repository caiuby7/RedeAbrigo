using RedeAbrigo.Data;
using RedeAbrigo.Models;
using Newtonsoft.Json;
using Microsoft.EntityFrameworkCore;

namespace RedeAbrigo.Services
{
    public class InventoryService
    {
        private readonly RedeAbrigoDbContext _context;

        public InventoryService(RedeAbrigoDbContext context)
        {
            _context = context;
        }

        public async Task<bool> UpdateStockAsync(Guid itemId, int adjustment)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var item = await _context.InventoryItems.FindAsync(itemId);
                if (item == null) return false;

                item.QuantityAvailable += adjustment;

                if (item.QuantityAvailable < 0)
                    throw new Exception("Estoque insuficiente");

                var syncItem = new SyncQueue
                {
                    Id = Guid.NewGuid(),
                    EntityName = nameof(InventoryItem),
                    EntityId = item.Id,
                    OperationType = OperationType.Update,
                    PayloadJson = JsonConvert.SerializeObject(new {
                        item.Id,
                        item.ShelterId,
                        item.ItemName,
                        item.QuantityAvailable,
                        item.MinimumThreshold
                    }),
                    CreatedAt = DateTime.Now,
                    Status = SyncStatus.Pending
                };

                _context.SyncQueues.Add(syncItem);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return true;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                ChangeTrackerCleanup.DiscardUnsaved(_context);
                Console.WriteLine($"[Erro] UpdateStockAsync: {ex.Message}");
                return false;
            }
        }
    }
}
