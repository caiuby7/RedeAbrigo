using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using RedeAbrigo.Data;
using RedeAbrigo.Models;

namespace RedeAbrigo.Services
{
    public class FieldOperationsService
    {
        private readonly RedeAbrigoDbContext _context;

        public FieldOperationsService(RedeAbrigoDbContext context)
        {
            _context = context;
        }

        public async Task<(bool Ok, string Message)> AdmitHouseholdAsync(Household household)
        {
            if (household.Members.Count == 0)
                return (false, "A família precisa ter ao menos uma pessoa.");

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var shelter = await _context.Shelters.FindAsync(household.ShelterId);
                if (shelter == null)
                    return (false, "Abrigo não encontrado.");

                if (shelter.CurrentOccupancy + household.Members.Count > shelter.MaxCapacity)
                    return (false, "Não há vaga para a família inteira. Ninguém foi separado.");

                household.Id = household.Id == Guid.Empty ? Guid.NewGuid() : household.Id;
                household.AdmittedAt = DateTime.Now;
                foreach (var member in household.Members)
                {
                    member.Id = member.Id == Guid.Empty ? Guid.NewGuid() : member.Id;
                    member.HouseholdId = household.Id;
                    member.PrioritySummary = DescribePriority(member);
                }

                household.HousingDestination = string.IsNullOrWhiteSpace(household.HousingDestination)
                    ? "AindaAguardando"
                    : ShelterLifecycleService.NormalizeHousingDestination(household.HousingDestination);
                shelter.CurrentOccupancy += household.Members.Count;
                var profile = await _context.ShelterProfiles.FindAsync(household.ShelterId);
                if (profile != null && profile.FirstAdmissionAt == null)
                    profile.FirstAdmissionAt = DateTime.Now;
                _context.Households.Add(household);
                Enqueue(nameof(Household), household.Id, OperationType.Create, household.Name, $"household:{household.Id}:admit");
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return (true, "Família acolhida junta.");
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                ChangeTrackerCleanup.DiscardUnsaved(_context);
                return (false, ex.Message);
            }
        }

        public async Task<(bool Ok, string Message)> ScanAsync(Guid shelterId, string barcode, int quantity, bool inbound, string performedBy)
        {
            if (quantity <= 0)
                return (false, "Informe uma quantidade maior que zero.");

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var item = await _context.CatalogItems.FirstOrDefaultAsync(c => c.Barcode == barcode);
                if (item == null)
                    return (false, "Código ainda não está no catálogo.");

                var balance = await _context.StockBalances
                    .FirstOrDefaultAsync(b => b.ShelterId == shelterId && b.CatalogItemId == item.Id);

                if (balance == null)
                {
                    balance = new StockBalance
                    {
                        Id = Guid.NewGuid(),
                        ShelterId = shelterId,
                        CatalogItemId = item.Id,
                        Quantity = 0
                    };
                    _context.StockBalances.Add(balance);
                }

                if (!inbound && balance.Quantity < quantity)
                    return (false, "Estoque insuficiente para essa saída.");

                balance.Quantity += inbound ? quantity : -quantity;
                _context.StockMovements.Add(new StockMovement
                {
                    Id = Guid.NewGuid(),
                    ShelterId = shelterId,
                    CatalogItemId = item.Id,
                    Quantity = quantity,
                    IsInbound = inbound,
                    Reason = inbound ? "Entrada por código" : "Saída por código",
                    PerformedBy = performedBy,
                    CreatedAt = DateTime.Now
                });
                Enqueue(nameof(StockBalance), balance.Id, OperationType.Update, item.Name, $"stock:{balance.Id}:{inbound}:{quantity}:{DateTime.Now.Ticks}");
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return (true, $"{item.Name}: saldo {balance.Quantity} {item.Unit}.");
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                ChangeTrackerCleanup.DiscardUnsaved(_context);
                return (false, ex.Message);
            }
        }

        public async Task<(bool Ok, string Message)> DeliverKitAsync(Guid shelterId, Guid kitId, string familyName, string performedBy)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var kit = await _context.ReliefKits.Include(k => k.Lines).ThenInclude(l => l.CatalogItem)
                    .FirstOrDefaultAsync(k => k.Id == kitId);
                if (kit == null)
                    return (false, "Kit não encontrado.");

                var balances = new List<StockBalance>();
                foreach (var line in kit.Lines)
                {
                    var balance = await _context.StockBalances
                        .FirstOrDefaultAsync(b => b.ShelterId == shelterId && b.CatalogItemId == line.CatalogItemId);
                    if (balance == null || balance.Quantity < line.Quantity)
                        return (false, $"Falta {line.CatalogItem.Name} para montar o kit.");
                    balances.Add(balance);
                }

                for (var i = 0; i < kit.Lines.Count; i++)
                {
                    var line = kit.Lines.ElementAt(i);
                    var balance = balances[i];
                    balance.Quantity -= line.Quantity;
                    _context.StockMovements.Add(new StockMovement
                    {
                        Id = Guid.NewGuid(),
                        ShelterId = shelterId,
                        CatalogItemId = line.CatalogItemId,
                        Quantity = line.Quantity,
                        IsInbound = false,
                        Reason = $"Entrega de {kit.Name} para {familyName}",
                        PerformedBy = performedBy,
                        CreatedAt = DateTime.Now
                    });
                }

                var delivery = new KitDelivery
                {
                    Id = Guid.NewGuid(),
                    ShelterId = shelterId,
                    KitId = kit.Id,
                    FamilyName = familyName,
                    DeliveredAt = DateTime.Now
                };
                _context.KitDeliveries.Add(delivery);
                Enqueue(nameof(KitDelivery), delivery.Id, OperationType.Create, $"{kit.Name} · {familyName}", $"kit:{delivery.Id}");
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return (true, $"{kit.Name} entregue para {familyName}.");
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                ChangeTrackerCleanup.DiscardUnsaved(_context);
                return (false, ex.Message);
            }
        }

        public async Task<(bool Ok, string Message)> DischargeHouseholdAsync(Guid householdId, string exitPath, string? housingDestination = null)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var household = await _context.Households.Include(h => h.Members).FirstOrDefaultAsync(h => h.Id == householdId);
                if (household == null) return (false, "Família não encontrada.");
                if (household.LeftAt != null) return (false, "Essa família já saiu.");
                var shelter = await _context.Shelters.FindAsync(household.ShelterId);
                if (shelter == null) return (false, "Abrigo não encontrado.");
                household.LeftAt = DateTime.Now;
                household.HousingDestination = ShelterLifecycleService.NormalizeHousingDestination(housingDestination, exitPath);
                household.ExitPath = string.IsNullOrWhiteSpace(exitPath)
                    ? ShelterLifecycleService.HousingLabel(household.HousingDestination)
                    : exitPath.Trim();
                shelter.CurrentOccupancy = Math.Max(0, shelter.CurrentOccupancy - household.Members.Count);
                Enqueue(nameof(Household), household.Id, OperationType.Update, household.Name, $"household:{household.Id}:sair:{DateTime.Now.Ticks}");
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return (true, "Saída registrada.");
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                ChangeTrackerCleanup.DiscardUnsaved(_context);
                return (false, ex.Message);
            }
        }

        public async Task<TeamMember> AddTeamAsync(Guid shelterId, string fullName, string role)
        {
            var member = new TeamMember
            {
                Id = Guid.NewGuid(),
                ShelterId = shelterId,
                FullName = fullName.Trim(),
                Role = string.IsNullOrWhiteSpace(role) ? "Voluntário" : role.Trim()
            };
            _context.TeamMembers.Add(member);
            Enqueue(nameof(TeamMember), member.Id, OperationType.Create, member.FullName, $"equipe:{member.Id}");
            await _context.SaveChangesAsync();
            return member;
        }

        public async Task<ShiftAssignment> AddShiftAsync(Guid teamMemberId, DateTime startsAt, DateTime endsAt)
        {
            if (endsAt <= startsAt) throw new ArgumentException("O fim do turno precisa ser depois do início.");
            var member = await _context.TeamMembers.FindAsync(teamMemberId) ?? throw new InvalidOperationException("Integrante não encontrado.");
            var shift = new ShiftAssignment
            {
                Id = Guid.NewGuid(),
                TeamMemberId = teamMemberId,
                StartsAt = startsAt,
                EndsAt = endsAt
            };
            _context.ShiftAssignments.Add(shift);
            Enqueue(nameof(ShiftAssignment), shift.Id, OperationType.Create, member.FullName, $"turno:{shift.Id}");
            await _context.SaveChangesAsync();
            return shift;
        }

        public async Task<FieldOccurrence> AddOccurrenceAsync(Guid shelterId, string kind, string description)
        {
            var item = new FieldOccurrence
            {
                Id = Guid.NewGuid(),
                ShelterId = shelterId,
                Kind = string.IsNullOrWhiteSpace(kind) ? "Geral" : kind.Trim(),
                Description = description.Trim(),
                OccurredAt = DateTime.Now
            };
            _context.FieldOccurrences.Add(item);
            Enqueue(nameof(FieldOccurrence), item.Id, OperationType.Create, item.Kind, $"ocorrencia:{item.Id}");
            await _context.SaveChangesAsync();
            return item;
        }

        public async Task<Referral> AddReferralAsync(Guid shelterId, Guid? memberId, string destination, string reason)
        {
            var item = new Referral
            {
                Id = Guid.NewGuid(),
                ShelterId = shelterId,
                HouseholdMemberId = memberId,
                Destination = destination.Trim(),
                Reason = reason.Trim(),
                ReferredAt = DateTime.Now
            };
            _context.Referrals.Add(item);
            Enqueue(nameof(Referral), item.Id, OperationType.Create, item.Destination, $"encaminhamento:{item.Id}");
            await _context.SaveChangesAsync();
            return item;
        }

        public async Task<object> SearchPeopleAsync(Guid shelterId, string query)
        {
            var term = query.Trim();
            _context.PersonSearches.Add(new PersonSearch
            {
                Id = Guid.NewGuid(),
                ShelterId = shelterId,
                Query = term,
                SearchedAt = DateTime.Now,
                Reunified = false
            });
            await _context.SaveChangesAsync();
            var members = await _context.HouseholdMembers
                .Include(m => m.Household)
                .Where(m => m.Household.ShelterId == shelterId && m.Household.LeftAt == null
                    && (m.FullName.Contains(term) || (m.DocumentNumber != null && m.DocumentNumber.Contains(term))))
                .OrderBy(m => m.FullName)
                .Take(30)
                .Select(m => new
                {
                    m.Id,
                    m.FullName,
                    m.DocumentNumber,
                    m.AgeYears,
                    m.PrioritySummary,
                    householdId = m.HouseholdId,
                    householdName = m.Household.Name
                })
                .ToListAsync();
            return new { query = term, results = members };
        }

        public static string DescribePriority(HouseholdMember member)
        {
            var tags = new List<string>();
            if (member.IsInfant || member.AgeYears is < 2) tags.Add("Lactente");
            if (member.IsAdolescent || member.AgeYears is >= 12 and < 18) tags.Add("Adolescente");
            if (member.AgeYears is < 12) tags.Add("Criança");
            if (member.AgeYears is >= 60) tags.Add("Idoso");
            if (member.IsPcd) tags.Add("PcD");
            if (member.IsPregnant) tags.Add("Gestante");
            if (member.IsLactating) tags.Add("Lactante");
            if (member.HasChronicCondition) tags.Add("Crônico");
            if (member.NeedsControlledMedication) tags.Add("Medicação controlada");
            return tags.Count == 0 ? "Sem prioridade específica" : string.Join(", ", tags);
        }

        private void Enqueue(string entityName, Guid entityId, OperationType operation, string payload, string idempotencyKey)
        {
            if (_context.SyncQueues.Local.Any(item => item.IdempotencyKey == idempotencyKey)
                || _context.SyncQueues.Any(item => item.IdempotencyKey == idempotencyKey))
                return;

            _context.SyncQueues.Add(new SyncQueue
            {
                Id = Guid.NewGuid(),
                EntityName = entityName,
                EntityId = entityId,
                OperationType = operation,
                PayloadJson = JsonConvert.SerializeObject(new { entityName, entityId, payload }),
                CreatedAt = DateTime.Now,
                Attempts = 0,
                Status = SyncStatus.Pending,
                IdempotencyKey = idempotencyKey,
                Channel = SyncChannel.LocalHub,
                DeviceId = "local-tablet"
            });
        }
    }
}
