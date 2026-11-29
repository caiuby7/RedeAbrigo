using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using RedeAbrigo.Data;
using RedeAbrigo.Models;

namespace RedeAbrigo.Services
{
    public class ShelterInspectionService
    {
        private readonly RedeAbrigoDbContext _db;

        public ShelterInspectionService(RedeAbrigoDbContext db) => _db = db;

        public static IReadOnlyList<InspectionChecklistItem> DefaultChecklist() => new[]
        {
            Item("rec.metragem", "Recepção e Triagem", "Área de recepção adequada (ref. ~20 m²)", true),
            Item("rec.equipe", "Recepção e Triagem", "Equipe de triagem presente (Assistência, Saúde e Defesa Civil)", true),
            Item("rec.fluxo", "Recepção e Triagem", "Fluxo de triagem e encaminhamento definido", false),
            Item("san.qtd", "Instalações Sanitárias", "Quantidade de banheiros suficiente para a capacidade", true),
            Item("san.genero", "Instalações Sanitárias", "Divisão por gênero e banheiro acessível", true),
            Item("san.funcionamento", "Instalações Sanitárias", "Descarga, tampa e porta em funcionamento", true),
            Item("san.acessibilidade", "Instalações Sanitárias", "Acesso para cadeirantes, barras e rampas com guarda-mão", true),
            Item("san.piso", "Instalações Sanitárias", "Piso antiderrapante, ventilação e iluminação", false),
            Item("san.extintor", "Instalações Sanitárias", "Extintores / segurança contra incêndio", true),
            Item("coz.existe", "Cozinha e Refeitório", "Cozinha e/ou refeitório disponíveis", false),
            Item("coz.capacidade", "Cozinha e Refeitório", "Capacidade de preparo compatível (ex.: fogão x público)", false),
            Item("coz.gas", "Cozinha e Refeitório", "Gás seguro (encanado ou botijão fora da cozinha)", true),
            Item("coz.pias", "Cozinha e Refeitório", "Torneiras/bicas/pias suficientes", false),
            Item("alo.salas", "Salas / Alojamentos", "Salas com metragem e possibilidade de alojamento", true),
            Item("alo.ventilacao", "Salas / Alojamentos", "Ventilação adequada nos alojamentos", true),
            Item("alo.tomadas", "Salas / Alojamentos", "Tomadas e portas com fechaduras", false),
            Item("ext.veiculos", "Área Externa e Segurança", "Acesso de veículos leves e pesados", true),
            Item("ext.entrada", "Área Externa e Segurança", "Entrada, sinalização e cercamento adequados", true),
            Item("ext.seguranca", "Área Externa e Segurança", "Segurança interna e externa organizada", true),
            Item("ext.spda", "Área Externa e Segurança", "SPDA (proteção contra descargas atmosféricas)", false),
            Item("ext.agua", "Área Externa e Segurança", "Reservatório/caixa d'água/cisterna com capacidade", true)
        };

        public async Task<Shelter?> GetShelterAsync(Guid shelterId) => await _db.Shelters.FindAsync(shelterId);

        public async Task<ShelterInspection> GetOrCreateAsync(Guid shelterId)
        {
            var inspection = await _db.ShelterInspections.FindAsync(shelterId);
            if (inspection != null) return EnsureChecklist(inspection);
            if (!await _db.Shelters.AnyAsync(s => s.Id == shelterId))
                throw new InvalidOperationException("Abrigo não encontrado.");

            inspection = new ShelterInspection
            {
                ShelterId = shelterId,
                ChecklistJson = SerializeChecklist(DefaultChecklist()),
                ActorsJson = "[]",
                UpdatedAt = DateTime.Now
            };
            _db.ShelterInspections.Add(inspection);
            await _db.SaveChangesAsync();
            return inspection;
        }

        public async Task<(bool Ok, string Message, ShelterInspection? Inspection, object? Evaluation)> SaveAsync(Guid shelterId, InspectionWrite input)
        {
            var shelter = await _db.Shelters.FindAsync(shelterId);
            if (shelter == null) return (false, "Abrigo não encontrado.", null, null);

            var inspection = await _db.ShelterInspections.FindAsync(shelterId) ?? new ShelterInspection { ShelterId = shelterId };
            var isNew = _db.Entry(inspection).State == EntityState.Detached;
            ApplyWrite(inspection, input);
            var evaluation = Evaluate(shelter, inspection);
            inspection.Aptitude = evaluation.Aptitude;
            inspection.Summary = evaluation.Summary;
            inspection.InspectedAt = DateTime.Now;
            inspection.UpdatedAt = DateTime.Now;

            if (isNew) _db.ShelterInspections.Add(inspection);

            if (shelter.Phase is ShelterPhase.PreCadastro or ShelterPhase.EmVistoria or ShelterPhase.Planejado or ShelterPhase.Apto)
            {
                shelter.Phase = evaluation.Aptitude switch
                {
                    AptitudeStatus.Apto => ShelterPhase.Apto,
                    AptitudeStatus.ComPendencias => ShelterPhase.EmVistoria,
                    AptitudeStatus.NaoApto => ShelterPhase.EmVistoria,
                    _ => ShelterPhase.EmVistoria
                };
            }

            var profile = await _db.ShelterProfiles.FindAsync(shelterId);
            if (profile != null)
            {
                profile.IsPreApproved = evaluation.Aptitude == AptitudeStatus.Apto;
                if (!string.IsNullOrWhiteSpace(input.ContingencyPlanRef))
                    profile.ContingencyNote = input.ContingencyPlanRef.Trim();
            }

            _db.SyncQueues.Add(new SyncQueue
            {
                Id = Guid.NewGuid(),
                EntityName = nameof(ShelterInspection),
                EntityId = shelterId,
                OperationType = OperationType.Update,
                PayloadJson = JsonConvert.SerializeObject(new { shelterId, aptitude = inspection.Aptitude.ToString() }),
                CreatedAt = DateTime.Now,
                Attempts = 0,
                Status = SyncStatus.Pending,
                IdempotencyKey = $"vistoria:{shelterId}:{DateTime.Now.Ticks}",
                Channel = SyncChannel.LocalHub,
                DeviceId = "local-tablet"
            });

            await _db.SaveChangesAsync();
            return (true, evaluation.Summary, inspection, ToEvaluationDto(evaluation));
        }

        public InspectionEvaluation Evaluate(Shelter shelter, ShelterInspection inspection)
        {
            var items = ReadChecklist(inspection);
            var criticalFail = items.Count(i => i.Critical && i.Status == nameof(ChecklistStatus.NaoConforme));
            var anyFail = items.Count(i => i.Status == nameof(ChecklistStatus.NaoConforme));
            var pending = items.Count(i => i.Status == nameof(ChecklistStatus.Pendente));
            var plan = ShelterPlanningService.Calculate(new PlanningInput
            {
                AreaSquareMeters = shelter.AreaM2,
                Occupancy = shelter.CurrentOccupancy,
                Standards = new PlanningStandards()
            });
            var toiletsGap = Math.Max(0, plan.ToiletsNeeded - Math.Max(inspection.BathroomsTotal, shelter.Toilets));
            var stoveHint = plan.AppliedCapacity <= 0 ? 0 : (int)Math.Ceiling(plan.AppliedCapacity / 250m);

            var aptitude = AptitudeStatus.Pendente;
            if (criticalFail > 0 || shelter.IsRiskArea) aptitude = AptitudeStatus.NaoApto;
            else if (anyFail > 0 || pending > 0 || toiletsGap > 0) aptitude = AptitudeStatus.ComPendencias;
            else if (items.Count > 0 && pending == 0 && anyFail == 0) aptitude = AptitudeStatus.Apto;

            var issues = items
                .Where(i => i.Status != nameof(ChecklistStatus.Conforme))
                .Select(i => $"{i.Area}: {i.Label} ({StatusLabel(i.Status)})")
                .ToList();
            if (shelter.IsRiskArea) issues.Insert(0, "Local em área de risco");
            if (toiletsGap > 0) issues.Add($"Faltam {toiletsGap} sanitário(s) para a capacidade estimada");

            var summary = aptitude switch
            {
                AptitudeStatus.Apto => $"Apto para liberação. Capacidade estimada: {plan.AppliedCapacity} pessoas.",
                AptitudeStatus.ComPendencias => $"Com pendências ({issues.Count}). Capacidade estimada: {plan.AppliedCapacity} pessoas.",
                AptitudeStatus.NaoApto => $"Não apto ({issues.Count} bloqueio(s)). Capacidade estimada: {plan.AppliedCapacity} pessoas.",
                _ => "Vistoria ainda pendente."
            };

            return new InspectionEvaluation
            {
                Aptitude = aptitude,
                Summary = summary,
                EstimatedCapacity = plan.AppliedCapacity,
                ToiletsNeeded = plan.ToiletsNeeded,
                ToiletsGap = toiletsGap,
                MattressesNeeded = plan.MattressesNeeded,
                StoveSetsNeeded = stoveHint,
                PendingCount = pending,
                NonCompliantCount = anyFail,
                CriticalNonCompliant = criticalFail,
                Issues = issues,
                Items = items
            };
        }

        public static object ToEvaluationDto(InspectionEvaluation evaluation) => new
        {
            aptitude = evaluation.Aptitude.ToString(),
            summary = evaluation.Summary,
            estimatedCapacity = evaluation.EstimatedCapacity,
            toiletsNeeded = evaluation.ToiletsNeeded,
            toiletsGap = evaluation.ToiletsGap,
            mattressesNeeded = evaluation.MattressesNeeded,
            stoveSetsNeeded = evaluation.StoveSetsNeeded,
            receptionReferenceM2 = 20,
            pendingCount = evaluation.PendingCount,
            nonCompliantCount = evaluation.NonCompliantCount,
            criticalNonCompliant = evaluation.CriticalNonCompliant,
            issues = evaluation.Issues,
            items = evaluation.Items
        };

        public static object ToResponse(ShelterInspection inspection, object? evaluation = null) => new
        {
            inspection.ShelterId,
            inspection.ContingencyPlanRef,
            actors = ReadActors(inspection),
            checklist = ReadChecklist(inspection),
            aptitude = inspection.Aptitude.ToString(),
            inspection.Summary,
            inspection.InspectedAt,
            inspection.UpdatedAt,
            metrics = new
            {
                inspection.ReceptionAreaM2,
                inspection.HasTriageSocialWorker,
                inspection.HasTriageHealth,
                inspection.HasTriageCivilDefense,
                inspection.BathroomsTotal,
                inspection.BathroomsFemale,
                inspection.BathroomsMale,
                inspection.BathroomsAccessible,
                inspection.KitchenExists,
                inspection.DiningAreaM2,
                inspection.GasType,
                inspection.GasOutsideKitchen,
                inspection.KitchenSinks,
                inspection.StoveBurners,
                inspection.RoomsCount,
                inspection.RoomsAreaM2,
                inspection.RoomsCanAdaptDormitory,
                inspection.VehicleAccessLight,
                inspection.VehicleAccessHeavy,
                inspection.HasFence,
                inspection.HasSpda,
                inspection.WaterTankLiters
            },
            evaluation
        };

        private static void ApplyWrite(ShelterInspection inspection, InspectionWrite input)
        {
            inspection.ContingencyPlanRef = input.ContingencyPlanRef?.Trim() ?? "";
            inspection.ActorsJson = SerializeActors(input.Actors ?? new List<InspectionActor>());
            var checklist = MergeChecklist(input.Checklist);
            inspection.ChecklistJson = SerializeChecklist(checklist);
            inspection.ReceptionAreaM2 = Math.Max(0, input.ReceptionAreaM2);
            inspection.HasTriageSocialWorker = input.HasTriageSocialWorker;
            inspection.HasTriageHealth = input.HasTriageHealth;
            inspection.HasTriageCivilDefense = input.HasTriageCivilDefense;
            inspection.BathroomsTotal = Math.Max(0, input.BathroomsTotal);
            inspection.BathroomsFemale = Math.Max(0, input.BathroomsFemale);
            inspection.BathroomsMale = Math.Max(0, input.BathroomsMale);
            inspection.BathroomsAccessible = Math.Max(0, input.BathroomsAccessible);
            inspection.KitchenExists = input.KitchenExists;
            inspection.DiningAreaM2 = Math.Max(0, input.DiningAreaM2);
            inspection.GasType = string.IsNullOrWhiteSpace(input.GasType) ? "NaoInformado" : input.GasType.Trim();
            inspection.GasOutsideKitchen = input.GasOutsideKitchen;
            inspection.KitchenSinks = Math.Max(0, input.KitchenSinks);
            inspection.StoveBurners = Math.Max(0, input.StoveBurners);
            inspection.RoomsCount = Math.Max(0, input.RoomsCount);
            inspection.RoomsAreaM2 = Math.Max(0, input.RoomsAreaM2);
            inspection.RoomsCanAdaptDormitory = input.RoomsCanAdaptDormitory;
            inspection.VehicleAccessLight = input.VehicleAccessLight;
            inspection.VehicleAccessHeavy = input.VehicleAccessHeavy;
            inspection.HasFence = input.HasFence;
            inspection.HasSpda = input.HasSpda;
            inspection.WaterTankLiters = Math.Max(0, input.WaterTankLiters);
        }

        private ShelterInspection EnsureChecklist(ShelterInspection inspection)
        {
            var current = ReadChecklist(inspection);
            if (current.Count == 0)
            {
                inspection.ChecklistJson = SerializeChecklist(DefaultChecklist());
                return inspection;
            }
            var map = current.ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);
            var merged = DefaultChecklist().Select(def =>
            {
                if (map.TryGetValue(def.Code, out var existing))
                {
                    def.Status = existing.Status;
                    def.Notes = existing.Notes;
                }
                return def;
            }).ToList();
            inspection.ChecklistJson = SerializeChecklist(merged);
            return inspection;
        }

        private static List<InspectionChecklistItem> MergeChecklist(List<InspectionChecklistItem>? incoming)
        {
            var map = (incoming ?? new List<InspectionChecklistItem>())
                .Where(i => !string.IsNullOrWhiteSpace(i.Code))
                .GroupBy(i => i.Code, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
            return DefaultChecklist().Select(def =>
            {
                if (map.TryGetValue(def.Code, out var item))
                {
                    def.Status = NormalizeStatus(item.Status);
                    def.Notes = item.Notes?.Trim();
                }
                return def;
            }).ToList();
        }

        private static List<InspectionChecklistItem> ReadChecklist(ShelterInspection inspection)
        {
            try
            {
                return JsonConvert.DeserializeObject<List<InspectionChecklistItem>>(inspection.ChecklistJson)
                       ?? DefaultChecklist().ToList();
            }
            catch
            {
                return DefaultChecklist().ToList();
            }
        }

        private static List<InspectionActor> ReadActors(ShelterInspection inspection)
        {
            try
            {
                return JsonConvert.DeserializeObject<List<InspectionActor>>(inspection.ActorsJson) ?? new List<InspectionActor>();
            }
            catch
            {
                return new List<InspectionActor>();
            }
        }

        private static string SerializeChecklist(IEnumerable<InspectionChecklistItem> items) =>
            JsonConvert.SerializeObject(items);

        private static string SerializeActors(IEnumerable<InspectionActor> actors) =>
            JsonConvert.SerializeObject(actors);

        private static InspectionChecklistItem Item(string code, string area, string label, bool critical) => new()
        {
            Code = code,
            Area = area,
            Label = label,
            Critical = critical,
            Status = nameof(ChecklistStatus.Pendente)
        };

        private static string NormalizeStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return "Pendente";
            var normalized = status.Trim();
            if (normalized.Equals("Conforme", StringComparison.OrdinalIgnoreCase)) return "Conforme";
            if (normalized.Equals("NaoConforme", StringComparison.OrdinalIgnoreCase)
                || normalized.Equals("Nao conforme", StringComparison.OrdinalIgnoreCase)
                || normalized.Equals("Não Conforme", StringComparison.OrdinalIgnoreCase)
                || normalized.Equals("Não conforme", StringComparison.OrdinalIgnoreCase))
                return "NaoConforme";
            return "Pendente";
        }

        private static string StatusLabel(string status) => status switch
        {
            "Conforme" => "Conforme",
            "NaoConforme" => "Não conforme",
            _ => "Pendente"
        };
    }

    public class InspectionWrite
    {
        public string? ContingencyPlanRef { get; set; }
        public List<InspectionActor>? Actors { get; set; }
        public List<InspectionChecklistItem>? Checklist { get; set; }
        public decimal ReceptionAreaM2 { get; set; }
        public bool HasTriageSocialWorker { get; set; }
        public bool HasTriageHealth { get; set; }
        public bool HasTriageCivilDefense { get; set; }
        public int BathroomsTotal { get; set; }
        public int BathroomsFemale { get; set; }
        public int BathroomsMale { get; set; }
        public int BathroomsAccessible { get; set; }
        public bool KitchenExists { get; set; }
        public decimal DiningAreaM2 { get; set; }
        public string? GasType { get; set; }
        public bool GasOutsideKitchen { get; set; }
        public int KitchenSinks { get; set; }
        public int StoveBurners { get; set; }
        public int RoomsCount { get; set; }
        public decimal RoomsAreaM2 { get; set; }
        public bool RoomsCanAdaptDormitory { get; set; }
        public bool VehicleAccessLight { get; set; }
        public bool VehicleAccessHeavy { get; set; }
        public bool HasFence { get; set; }
        public bool HasSpda { get; set; }
        public decimal WaterTankLiters { get; set; }
    }

    public class InspectionEvaluation
    {
        public AptitudeStatus Aptitude { get; set; }
        public string Summary { get; set; } = string.Empty;
        public int EstimatedCapacity { get; set; }
        public int ToiletsNeeded { get; set; }
        public int ToiletsGap { get; set; }
        public int MattressesNeeded { get; set; }
        public int StoveSetsNeeded { get; set; }
        public int PendingCount { get; set; }
        public int NonCompliantCount { get; set; }
        public int CriticalNonCompliant { get; set; }
        public List<string> Issues { get; set; } = new();
        public List<InspectionChecklistItem> Items { get; set; } = new();
    }
}
