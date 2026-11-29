using Microsoft.EntityFrameworkCore;
using RedeAbrigo.Data;
using RedeAbrigo.Models;

namespace RedeAbrigo.Services
{
    public class ShelterLifecycleService
    {
        private readonly RedeAbrigoDbContext _db;

        public ShelterLifecycleService(RedeAbrigoDbContext db) => _db = db;

        public async Task<(bool Ok, string Message)> ActivateAsync(Guid shelterId)
        {
            var shelter = await _db.Shelters.FindAsync(shelterId);
            if (shelter == null) return (false, "Abrigo não encontrado.");
            if (shelter.IsRiskArea) return (false, "Abrigo em área de risco não pode ser ativado sem revisão.");
            if (shelter.MaxCapacity <= 0) return (false, "Defina a capacidade antes de ativar.");
            var inspection = await _db.ShelterInspections.FindAsync(shelterId);
            if (inspection?.Aptitude == AptitudeStatus.NaoApto)
                return (false, "Abrigo não apto na vistoria. Resolva as não conformidades críticas antes de ativar.");
            shelter.Phase = ShelterPhase.Ativo;
            var profile = await _db.ShelterProfiles.FindAsync(shelterId);
            if (profile != null)
            {
                profile.IsPreApproved = true;
                profile.ActivatedAt = DateTime.Now;
                profile.DeactivatedAt = null;
                if (profile.ActivationTargetHours <= 0) profile.ActivationTargetHours = 48;
            }
            _db.SyncQueues.Add(Pending("Shelter", shelter.Id, $"abrigo:{shelter.Id}:ativar:{DateTime.Now.Ticks}", shelter.Name));
            await _db.SaveChangesAsync();

            var message = "Abrigo ativado.";
            if (profile?.EventStartedAt != null)
            {
                var hours = (DateTime.Now - profile.EventStartedAt.Value).TotalHours;
                var target = profile.ActivationTargetHours <= 0 ? 48 : profile.ActivationTargetHours;
                message = hours <= target
                    ? $"Abrigo ativado em {hours:0.#} h (meta {target} h)."
                    : $"Abrigo ativado em {hours:0.#} h — acima da meta de {target} h (referência antiga ~72 h).";
            }
            return (true, message);
        }

        public async Task<(bool Ok, string Message)> DeactivateAsync(Guid shelterId, string lesson, string kind = "Licao")
        {
            var shelter = await _db.Shelters.FirstOrDefaultAsync(s => s.Id == shelterId);
            if (shelter == null) return (false, "Abrigo não encontrado.");
            if (shelter.CurrentOccupancy > 0) return (false, "Ainda há pessoas acolhidas. Faça a saída antes de desativar.");
            shelter.Phase = ShelterPhase.Desativado;
            var profile = await _db.ShelterProfiles.FindAsync(shelterId);
            if (profile != null) profile.DeactivatedAt = DateTime.Now;
            if (!string.IsNullOrWhiteSpace(lesson))
            {
                _db.LessonsLearned.Add(new LessonLearned
                {
                    Id = Guid.NewGuid(),
                    ShelterId = shelterId,
                    Kind = NormalizeLessonKind(kind),
                    Note = lesson.Trim(),
                    CreatedAt = DateTime.Now
                });
            }
            _db.SyncQueues.Add(Pending("Shelter", shelter.Id, $"abrigo:{shelter.Id}:desativar:{DateTime.Now.Ticks}", shelter.Name));
            await _db.SaveChangesAsync();
            return (true, "Abrigo desativado.");
        }

        public async Task<OperationalReport> BuildReportAsync(Guid shelterId)
        {
            var shelter = await _db.Shelters.FindAsync(shelterId) ?? throw new InvalidOperationException("Abrigo não encontrado.");
            var city = await _db.Municipalities.FirstOrDefaultAsync();
            var layout = await _db.ShelterLayouts.FindAsync(shelterId);
            var profile = await _db.ShelterProfiles.FindAsync(shelterId);
            var balances = await _db.StockBalances.Include(b => b.CatalogItem).Where(b => b.ShelterId == shelterId).ToListAsync();
            int Sum(Func<CatalogItem, bool> match) => balances.Where(b => match(b.CatalogItem)).Sum(b => b.Quantity);
            var active = await _db.Households.Include(h => h.Members).Where(h => h.ShelterId == shelterId && h.LeftAt == null).ToListAsync();
            var pcd = active.SelectMany(h => h.Members).Count(m => m.IsPcd);
            var pets = active.Sum(h => h.PetCount);
            var pending = await _db.SyncQueues.CountAsync(s => s.Status == SyncStatus.Pending);
            var services = ServiceFlags(layout, profile);
            return OperationalReportService.Build(new ShelterSnapshot
            {
                ShelterName = shelter.Name,
                AreaSquareMeters = shelter.AreaM2,
                Occupancy = shelter.CurrentOccupancy,
                ManualCapacity = profile?.ManualCapacity,
                CapacityJustification = shelter.CapacityJustification,
                ToiletsAvailable = shelter.Toilets,
                AccessibleBeds = profile?.AccessibleBeds ?? 0,
                PetSpaces = profile?.PetSpaces ?? 0,
                PcdPeople = pcd,
                PetsAdmitted = pets,
                WaterLitersOnHand = Sum(i => i.Category == "Água" || i.Name.Contains("água", StringComparison.OrdinalIgnoreCase)),
                MattressesOnHand = Sum(i => i.Name.Contains("colchonete", StringComparison.OrdinalIgnoreCase)),
                BlanketsOnHand = Sum(i => i.Name.Contains("cobertor", StringComparison.OrdinalIgnoreCase)),
                HygieneKitsOnHand = Sum(i => i.Category == "Higiene"),
                FoodBasketsOnHand = Sum(i => i.Category == "Alimento"),
                FamiliesWithoutHousing = active.Count(h => h.HousingDestination == "AindaAguardando" || h.ExitPath == "Ainda no abrigo"),
                PendingSync = pending,
                ServicesActive = services.Count(x => x),
                ServicesTracked = services.Length,
                Standards = city == null ? null : new PlanningStandards
                {
                    SquareMetersPerPerson = city.SquareMetersPerPerson,
                    PlanningDays = city.PlanningDays,
                    PeoplePerToilet = city.PeoplePerToilet,
                    PeoplePerSink = city.PeoplePerSink,
                    PeoplePerShower = city.PeoplePerShower,
                    WaterLitersPerPersonPerDay = city.WaterLitersPerPersonPerDay
                }
            });
        }

        public async Task<object> BuildTransitionAsync(Guid shelterId)
        {
            var shelter = await _db.Shelters.FindAsync(shelterId) ?? throw new InvalidOperationException("Abrigo não encontrado.");
            var profile = await _db.ShelterProfiles.FindAsync(shelterId);
            var layout = await _db.ShelterLayouts.FindAsync(shelterId);
            var households = await _db.Households.Include(h => h.Members).Where(h => h.ShelterId == shelterId).ToListAsync();
            var active = households.Where(h => h.LeftAt == null).ToList();
            var left = households.Where(h => h.LeftAt != null).ToList();
            var anchor = profile?.ActivatedAt == default ? profile?.EventStartedAt : profile?.ActivatedAt;
            if (anchor == null || anchor == default) anchor = shelter.CreatedAt;

            DateTime Mark(int days) => anchor!.Value.Date.AddDays(days);
            int WaitingAt(DateTime when) => households.Count(h =>
                h.AdmittedAt <= when
                && (h.LeftAt == null || h.LeftAt > when)
                && (h.HousingDestination == "AindaAguardando" || string.IsNullOrWhiteSpace(h.HousingDestination)));

            var services = ServiceFlags(layout, profile);
            var servicePct = services.Length == 0 ? 0 : Math.Round(100.0 * services.Count(x => x) / services.Length, 1);

            double? hoursToActivate = null;
            if (profile?.EventStartedAt != null && profile.ActivatedAt != default)
                hoursToActivate = Math.Round((profile.ActivatedAt - profile.EventStartedAt.Value).TotalHours, 1);

            double? hoursToFirstAdmission = null;
            if (profile != null && profile.ActivatedAt != default && profile.FirstAdmissionAt != null)
                hoursToFirstAdmission = Math.Round((profile.FirstAdmissionAt.Value - profile.ActivatedAt).TotalHours, 1);

            var avgDaysToHousing = left
                .Where(h => h.HousingDestination is not ("AindaAguardando" or null or ""))
                .Select(h => (h.LeftAt!.Value - h.AdmittedAt).TotalDays)
                .DefaultIfEmpty()
                .Average();

            return new
            {
                shelterId = shelter.Id,
                shelterName = shelter.Name,
                phase = shelter.Phase.ToString(),
                eventStartedAt = profile?.EventStartedAt,
                activatedAt = profile?.ActivatedAt == default ? (DateTime?)null : profile?.ActivatedAt,
                firstAdmissionAt = profile?.FirstAdmissionAt,
                plannedDeactivationAt = profile?.PlannedDeactivationAt,
                deactivatedAt = profile?.DeactivatedAt,
                activationTargetHours = profile?.ActivationTargetHours <= 0 ? 48 : profile?.ActivationTargetHours ?? 48,
                hoursToActivate,
                hoursToFirstAdmission,
                activationWithinTarget = hoursToActivate == null ? (bool?)null : hoursToActivate <= (profile?.ActivationTargetHours <= 0 ? 48 : profile!.ActivationTargetHours),
                occupancy = shelter.CurrentOccupancy,
                capacity = shelter.MaxCapacity,
                familiesActive = active.Count,
                familiesWaitingHousing = active.Count(h => h.HousingDestination == "AindaAguardando"),
                familiesLeft = left.Count,
                averageDaysToHousing = left.Count == 0 ? (double?)null : Math.Round(avgDaysToHousing, 1),
                servicesPercent = servicePct,
                services = new
                {
                    water = layout?.HasPotableWater == true || profile?.HasPotableWater == true,
                    power = layout?.HasPower == true || profile?.HasPower == true,
                    sanitation = (shelter.Toilets > 0) || profile?.HasSanitation == true,
                    food = profile?.HasFoodService == true,
                    health = layout?.HasHealthIsolation == true || profile?.HasHealthService == true,
                    psychosocial = profile?.HasPsychosocialSupport == true,
                    security = layout?.HasSecurityLighting == true || profile?.HasSecurity == true,
                    community = profile?.HasCommunityBoard == true
                },
                milestones = new[]
                {
                    new { code = "T+30", at = Mark(30), waitingHousing = WaitingAt(Mark(30)), due = DateTime.Now.Date >= Mark(30) },
                    new { code = "T+90", at = Mark(90), waitingHousing = WaitingAt(Mark(90)), due = DateTime.Now.Date >= Mark(90) },
                    new { code = "T+180", at = Mark(180), waitingHousing = WaitingAt(Mark(180)), due = DateTime.Now.Date >= Mark(180) }
                },
                destinations = households.GroupBy(h => string.IsNullOrWhiteSpace(h.HousingDestination) ? "AindaAguardando" : h.HousingDestination)
                    .Select(g => new { destination = g.Key, count = g.Count() })
                    .OrderByDescending(x => x.count)
                    .ToList(),
                contingencyNote = profile?.ContingencyNote,
                coeContact = profile?.CoeContact,
                intermunicipalNote = profile?.IntermunicipalNote
            };
        }

        public static string NormalizeLessonKind(string? kind) => kind switch
        {
            "BoaPratica" => "BoaPratica",
            "Falha" => "Falha",
            _ => "Licao"
        };

        public static string NormalizeHousingDestination(string? value, string? exitPath = null)
        {
            var raw = (value ?? "").Trim();
            if (raw is "RetornoMoradia" or "AluguelSocial" or "Reassentamento" or "Transferencia" or "AindaAguardando")
                return raw;
            var path = (exitPath ?? "").Trim();
            if (path.Contains("aluguel", StringComparison.OrdinalIgnoreCase) || path.Contains("reparo", StringComparison.OrdinalIgnoreCase))
                return "AluguelSocial";
            if (path.Contains("reassent", StringComparison.OrdinalIgnoreCase) || path.Contains("interior", StringComparison.OrdinalIgnoreCase))
                return "Reassentamento";
            if (path.Contains("transfer", StringComparison.OrdinalIgnoreCase))
                return "Transferencia";
            if (path.Contains("retorno", StringComparison.OrdinalIgnoreCase) || path.Contains("moradia", StringComparison.OrdinalIgnoreCase))
                return "RetornoMoradia";
            if (string.IsNullOrWhiteSpace(path) || path.Contains("ainda", StringComparison.OrdinalIgnoreCase))
                return "AindaAguardando";
            return "RetornoMoradia";
        }

        public static string HousingLabel(string destination) => destination switch
        {
            "RetornoMoradia" => "Retorno à moradia",
            "AluguelSocial" => "Aluguel social / reparo",
            "Reassentamento" => "Reassentamento / interiorização",
            "Transferencia" => "Transferência",
            _ => "Ainda aguarda solução habitacional"
        };

        private static bool[] ServiceFlags(ShelterLayout? layout, ShelterProfile? profile) => new[]
        {
            layout?.HasPotableWater == true || profile?.HasPotableWater == true,
            layout?.HasPower == true || profile?.HasPower == true,
            (layout?.Sinks ?? 0) > 0 || (layout?.Showers ?? 0) > 0 || profile?.HasSanitation == true,
            profile?.HasFoodService == true,
            layout?.HasHealthIsolation == true || profile?.HasHealthService == true,
            profile?.HasPsychosocialSupport == true,
            layout?.HasSecurityLighting == true || profile?.HasSecurity == true,
            profile?.HasCommunityBoard == true
        };

        private static SyncQueue Pending(string entity, Guid id, string key, string payload) => new()
        {
            Id = Guid.NewGuid(),
            EntityName = entity,
            EntityId = id,
            OperationType = OperationType.Update,
            PayloadJson = payload,
            CreatedAt = DateTime.Now,
            Status = SyncStatus.Pending,
            Attempts = 0,
            IdempotencyKey = key,
            Channel = SyncChannel.Cloud,
            DeviceId = "api"
        };
    }
}
