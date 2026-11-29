using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using RedeAbrigo.Data;
using RedeAbrigo.Models;
using System;
using System.Threading.Tasks;

namespace RedeAbrigo.Services
{
    public class ShelterService
    {
        private readonly RedeAbrigoDbContext _context;

        public ShelterService(RedeAbrigoDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Realiza o check-in de um membro e atualiza a ocupação do abrigo de forma atômica,
        /// registrando a operação na fila de sincronização.
        /// </summary>
        public async Task<bool> CheckInMemberAsync(FamilyMember member)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // 1. Buscar abrigo
                var shelter = await _context.Shelters.FindAsync(member.ShelterId);
                if (shelter == null) throw new Exception("Abrigo não encontrado");

                // 2. Validar capacidade
                if (shelter.CurrentOccupancy >= shelter.MaxCapacity)
                    throw new Exception("Capacidade máxima atingida");

                // 3. Atualizar ocupação
                shelter.CurrentOccupancy++;
                member.CheckInDate = DateTime.Now;
                member.Status = MemberStatus.CheckedIn;

                // 4. Salvar membro
                _context.FamilyMembers.Add(member);

                // 5. Registrar na Fila de Sincronização (Outbox Pattern)
                var syncItem = new SyncQueue
                {
                    Id = Guid.NewGuid(),
                    EntityName = nameof(FamilyMember),
                    EntityId = member.Id,
                    OperationType = OperationType.Create,
                    PayloadJson = JsonConvert.SerializeObject(new { 
                        member.Id, 
                        member.ShelterId, 
                        member.FullName, 
                        member.DocumentNumber, 
                        member.IsHeadOfFamily, 
                        member.SpecialNeeds, 
                        member.CheckInDate, 
                        member.Status 
                    }),
                    CreatedAt = DateTime.Now,
                    Status = SyncStatus.Pending,
                    Attempts = 0
                };
                _context.SyncQueues.Add(syncItem);

                // 6. Commit atômico
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return true;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                ChangeTrackerCleanup.DiscardUnsaved(_context);
                Console.WriteLine($"[Erro] CheckInMemberAsync: {ex.Message}");
                return false;
            }
        }
    }
}
