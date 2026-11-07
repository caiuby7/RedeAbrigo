using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RedeAbrigo.Data;
using RedeAbrigo.Models;
using RedeAbrigo.Services;

namespace RedeAbrigo
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("=== RedeAbrigo - Sistema de Gestão de Crise (Offline-First) ===");

            // 1. Configuração do Banco de Dados SQLite Local
            var dbPath = Path.Combine(AppContext.BaseDirectory, "RedeAbrigo.db");
            var optionsBuilder = new DbContextOptionsBuilder<RedeAbrigoDbContext>();
            optionsBuilder.UseSqlite($"Data Source={dbPath}");

            using var context = new RedeAbrigoDbContext(optionsBuilder.Options);
            
            // Garantir que o banco de dados seja criado
            await context.Database.EnsureCreatedAsync();
            Console.WriteLine($"Banco de dados inicializado em: {dbPath}");

            // 2. Inicialização dos Serviços
            var shelterService = new ShelterService(context);
            var inventoryService = new InventoryService(context);
            var syncService = new SyncService(context);

            // 3. Setup Inicial - Criar um Abrigo
            var shelter = await context.Shelters.FirstOrDefaultAsync();
            if (shelter == null)
            {
                shelter = new Shelter
                {
                    Id = Guid.NewGuid(),
                    Name = "Abrigo Central Esperança",
                    MaxCapacity = 100,
                    CurrentOccupancy = 0,
                    IsSynced = false
                };
                context.Shelters.Add(shelter);
                
                var water = new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ShelterId = shelter.Id,
                    ItemName = "Água Potável (L)",
                    QuantityAvailable = 500,
                    MinimumThreshold = 100
                };
                context.InventoryItems.Add(water);
                
                await context.SaveChangesAsync();
                Console.WriteLine($"Abrigo '{shelter.Name}' criado com sucesso.");
            }

            // 4. Fluxo de Operação Local (Offline)
            Console.WriteLine("\n--- Realizando Check-in de Cidadão ---");
            var newMember = new FamilyMember
            {
                Id = Guid.NewGuid(),
                ShelterId = shelter.Id,
                FullName = "João da Silva",
                DocumentNumber = "123.456.789-00",
                IsHeadOfFamily = true,
                SpecialNeeds = "Diabético, Hipertenso",
            };

            var success = await shelterService.CheckInMemberAsync(newMember);
            if (success)
            {
                Console.WriteLine($"Check-in realizado: {newMember.FullName}");
                Console.WriteLine($"Ocupação Atual: {shelter.CurrentOccupancy}/{shelter.MaxCapacity}");
            }

            // 5. Fluxo de Estoque
            Console.WriteLine("\n--- Atualizando Estoque ---");
            var item = await context.InventoryItems.FirstAsync();
            await inventoryService.UpdateStockAsync(item.Id, -50); // Consumo de 50 litros
            Console.WriteLine($"Item: {item.ItemName} | Nova Quantidade: {item.QuantityAvailable}");

            // 6. Demonstração da Fila de Sincronização
            var pendingSync = await context.SyncQueues.CountAsync(s => s.Status == SyncStatus.Pending);
            Console.WriteLine($"\nItens pendentes na fila de sincronização: {pendingSync}");

            // 7. Processamento de Sincronização (Simulando conexão restabelecida)
            Console.WriteLine("\n--- Iniciando Sincronização com Cloud ---");
            await syncService.ProcessSyncQueueAsync();

            var totalSynced = await context.SyncQueues.CountAsync(s => s.Status == SyncStatus.Synced);
            Console.WriteLine($"Sincronização concluída. Total de itens sincronizados: {totalSynced}");
            
            Console.WriteLine("\n=== Operação Finalizada com Sucesso ===");
        }
    }
}
