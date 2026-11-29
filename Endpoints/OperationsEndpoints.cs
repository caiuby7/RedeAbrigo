using Microsoft.EntityFrameworkCore;
using RedeAbrigo.Data;
using RedeAbrigo.Models;
using RedeAbrigo.Services;

namespace RedeAbrigo.Endpoints
{
    public static class OperationsEndpoints
    {
        public static void MapOperations(this WebApplication app)
        {
            var api = app.MapGroup("/api");

            api.MapGet("/abrigos/{id:guid}/familias", async (Guid id, RedeAbrigoDbContext db) =>
            {
                var rows = await db.Households.Include(h => h.Members)
                    .Where(h => h.ShelterId == id)
                    .OrderByDescending(h => h.AdmittedAt)
                    .ToListAsync();
                return rows.Select(h => new
                {
                    h.Id,
                    h.Name,
                    h.ExitPath,
                    h.HousingDestination,
                    h.AdmittedAt,
                    h.LeftAt,
                    h.ConsentRecorded,
                    h.PetCount,
                    h.NeedsAccessibleArea,
                    members = h.Members.Select(m => new
                    {
                        m.Id,
                        m.FullName,
                        m.DocumentNumber,
                        m.AgeYears,
                        m.IsPcd,
                        m.IsPregnant,
                        m.IsLactating,
                        m.IsInfant,
                        m.IsAdolescent,
                        m.HasChronicCondition,
                        m.NeedsControlledMedication,
                        m.PrioritySummary
                    })
                });
            });

            api.MapPost("/abrigos/{id:guid}/familias", async (Guid id, AdmitRequest input, RedeAbrigoDbContext db) =>
            {
                if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest("Informe o nome da família.");
                if (input.Members == null || input.Members.Count == 0) return Results.BadRequest("Inclua ao menos uma pessoa.");
                if (!input.ConsentRecorded) return Results.BadRequest("Registre o consentimento antes de acolher.");
                var field = new FieldOperationsService(db);
                var household = new Household
                {
                    Id = Guid.NewGuid(),
                    ShelterId = id,
                    Name = input.Name.Trim(),
                    ConsentRecorded = input.ConsentRecorded,
                    PetCount = Math.Max(0, input.PetCount),
                    NeedsAccessibleArea = input.NeedsAccessibleArea,
                    Members = input.Members.Select(m => new HouseholdMember
                    {
                        Id = Guid.NewGuid(),
                        FullName = m.FullName.Trim(),
                        DocumentNumber = string.IsNullOrWhiteSpace(m.DocumentNumber) ? null : m.DocumentNumber.Trim(),
                        AgeYears = m.AgeYears,
                        IsPcd = m.IsPcd,
                        IsPregnant = m.IsPregnant,
                        IsLactating = m.IsLactating,
                        IsInfant = m.IsInfant || m.AgeYears is < 2,
                        IsAdolescent = m.IsAdolescent || m.AgeYears is >= 12 and < 18,
                        HasChronicCondition = m.HasChronicCondition,
                        NeedsControlledMedication = m.NeedsControlledMedication
                    }).ToList()
                };
                var result = await field.AdmitHouseholdAsync(household);
                return result.Ok ? Results.Ok(new { message = result.Message, householdId = household.Id }) : Results.BadRequest(result.Message);
            });

            api.MapPost("/familias/{id:guid}/saida", async (Guid id, DischargeRequest input, RedeAbrigoDbContext db) =>
            {
                var field = new FieldOperationsService(db);
                var result = await field.DischargeHouseholdAsync(id, input.ExitPath ?? "", input.HousingDestination);
                return result.Ok ? Results.Ok(new { message = result.Message }) : Results.BadRequest(result.Message);
            });

            api.MapGet("/kits", async (RedeAbrigoDbContext db) =>
            {
                var kits = await db.ReliefKits.Include(k => k.Lines).ThenInclude(l => l.CatalogItem)
                    .OrderBy(k => k.Name).ToListAsync();
                return kits.Select(k => new
                {
                    k.Id,
                    k.Name,
                    k.Purpose,
                    lines = k.Lines.Select(l => new
                    {
                        l.Id,
                        l.CatalogItemId,
                        l.Quantity,
                        itemName = l.CatalogItem?.Name,
                        unit = l.CatalogItem?.Unit
                    })
                });
            });

            api.MapPost("/kits", async (KitWrite input, RedeAbrigoDbContext db) =>
            {
                if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest("Informe o nome do kit.");
                if (input.Lines == null || input.Lines.Count == 0) return Results.BadRequest("Inclua ao menos um item no kit.");
                var kit = new ReliefKit
                {
                    Id = Guid.NewGuid(),
                    Name = input.Name.Trim(),
                    Purpose = input.Purpose?.Trim() ?? "",
                    Lines = input.Lines.Select(l => new ReliefKitLine
                    {
                        Id = Guid.NewGuid(),
                        CatalogItemId = l.CatalogItemId,
                        Quantity = Math.Max(1, l.Quantity)
                    }).ToList()
                };
                foreach (var line in kit.Lines) line.KitId = kit.Id;
                db.ReliefKits.Add(kit);
                await db.SaveChangesAsync();
                return Results.Created($"/api/kits/{kit.Id}", new { kit.Id, kit.Name, kit.Purpose });
            });

            api.MapPost("/abrigos/{id:guid}/kits/entregar", async (Guid id, DeliverKitRequest input, RedeAbrigoDbContext db, HttpRequest request) =>
            {
                if (string.IsNullOrWhiteSpace(input.FamilyName)) return Results.BadRequest("Informe a família.");
                var field = new FieldOperationsService(db);
                var who = request.HttpContext.Items["UserName"] as string ?? "campo";
                var result = await field.DeliverKitAsync(id, input.KitId, input.FamilyName, who);
                return result.Ok ? Results.Ok(new { message = result.Message }) : Results.BadRequest(result.Message);
            });

            api.MapGet("/abrigos/{id:guid}/kits/entregas", async (Guid id, RedeAbrigoDbContext db) =>
                await db.KitDeliveries.Where(d => d.ShelterId == id).OrderByDescending(d => d.DeliveredAt).Take(50).ToListAsync());

            api.MapGet("/abrigos/{id:guid}/equipe", async (Guid id, RedeAbrigoDbContext db) =>
            {
                var team = await db.TeamMembers.Where(t => t.ShelterId == id).OrderBy(t => t.FullName).ToListAsync();
                var shifts = await db.ShiftAssignments.Include(s => s.TeamMember)
                    .Where(s => s.TeamMember.ShelterId == id)
                    .OrderByDescending(s => s.StartsAt).Take(50).ToListAsync();
                return new
                {
                    team,
                    shifts = shifts.Select(s => new { s.Id, s.TeamMemberId, teamName = s.TeamMember.FullName, s.StartsAt, s.EndsAt })
                };
            });

            api.MapPost("/abrigos/{id:guid}/equipe", async (Guid id, TeamWrite input, RedeAbrigoDbContext db) =>
            {
                if (string.IsNullOrWhiteSpace(input.FullName)) return Results.BadRequest("Informe o nome.");
                var field = new FieldOperationsService(db);
                var member = await field.AddTeamAsync(id, input.FullName, input.Role ?? "Voluntário");
                return Results.Created($"/api/equipe/{member.Id}", member);
            });

            api.MapPost("/equipe/{id:guid}/turnos", async (Guid id, ShiftWrite input, RedeAbrigoDbContext db) =>
            {
                try
                {
                    var field = new FieldOperationsService(db);
                    var shift = await field.AddShiftAsync(id, input.StartsAt, input.EndsAt);
                    return Results.Ok(shift);
                }
                catch (Exception ex)
                {
                    return Results.BadRequest(ex.Message);
                }
            });

            api.MapGet("/abrigos/{id:guid}/ocorrencias", async (Guid id, RedeAbrigoDbContext db) =>
                await db.FieldOccurrences.Where(o => o.ShelterId == id).OrderByDescending(o => o.OccurredAt).Take(50).ToListAsync());

            api.MapPost("/abrigos/{id:guid}/ocorrencias", async (Guid id, OccurrenceWrite input, RedeAbrigoDbContext db) =>
            {
                if (string.IsNullOrWhiteSpace(input.Description)) return Results.BadRequest("Descreva a ocorrência.");
                var field = new FieldOperationsService(db);
                var item = await field.AddOccurrenceAsync(id, input.Kind ?? "Geral", input.Description);
                return Results.Ok(item);
            });

            api.MapGet("/abrigos/{id:guid}/encaminhamentos", async (Guid id, RedeAbrigoDbContext db) =>
                await db.Referrals.Where(r => r.ShelterId == id).OrderByDescending(r => r.ReferredAt).Take(50).ToListAsync());

            api.MapPost("/abrigos/{id:guid}/encaminhamentos", async (Guid id, ReferralWrite input, RedeAbrigoDbContext db) =>
            {
                if (string.IsNullOrWhiteSpace(input.Destination) || string.IsNullOrWhiteSpace(input.Reason))
                    return Results.BadRequest("Informe destino e motivo.");
                var field = new FieldOperationsService(db);
                var item = await field.AddReferralAsync(id, input.HouseholdMemberId, input.Destination, input.Reason);
                return Results.Ok(item);
            });

            api.MapPost("/abrigos/{id:guid}/busca", async (Guid id, SearchWrite input, RedeAbrigoDbContext db) =>
            {
                if (string.IsNullOrWhiteSpace(input.Query)) return Results.BadRequest("Informe o nome ou documento.");
                var field = new FieldOperationsService(db);
                return Results.Ok(await field.SearchPeopleAsync(id, input.Query));
            });

            api.MapPost("/abrigos/{id:guid}/ativar", async (Guid id, RedeAbrigoDbContext db) =>
            {
                var life = new ShelterLifecycleService(db);
                var result = await life.ActivateAsync(id);
                return result.Ok ? Results.Ok(new { message = result.Message }) : Results.BadRequest(result.Message);
            });

            api.MapPost("/abrigos/{id:guid}/desativar", async (Guid id, DeactivateRequest input, RedeAbrigoDbContext db) =>
            {
                var life = new ShelterLifecycleService(db);
                var result = await life.DeactivateAsync(id, input.Lesson ?? "", input.Kind ?? "Licao");
                return result.Ok ? Results.Ok(new { message = result.Message }) : Results.BadRequest(result.Message);
            });

            api.MapGet("/abrigos/{id:guid}/relatorio", async (Guid id, RedeAbrigoDbContext db) =>
            {
                try
                {
                    var life = new ShelterLifecycleService(db);
                    var report = await life.BuildReportAsync(id);
                    var transition = await life.BuildTransitionAsync(id);
                    return Results.Ok(new
                    {
                        resumo = report.ExecutiveSummary,
                        plan = report.Plan,
                        gaps = report.Gaps,
                        transicao = transition,
                        json = report.ToJson(),
                        csv = report.ToCsv()
                    });
                }
                catch (Exception ex)
                {
                    return Results.BadRequest(ex.Message);
                }
            });

            api.MapGet("/abrigos/{id:guid}/transicao", async (Guid id, RedeAbrigoDbContext db) =>
            {
                try
                {
                    var life = new ShelterLifecycleService(db);
                    return Results.Ok(await life.BuildTransitionAsync(id));
                }
                catch (Exception ex)
                {
                    return Results.BadRequest(ex.Message);
                }
            });

            api.MapGet("/abrigos/{id:guid}/licoes", async (Guid id, RedeAbrigoDbContext db) =>
                await db.LessonsLearned.Where(l => l.ShelterId == id).OrderByDescending(l => l.CreatedAt).ToListAsync());

            api.MapPost("/abrigos/{id:guid}/licoes", async (Guid id, LessonWrite input, RedeAbrigoDbContext db) =>
            {
                if (string.IsNullOrWhiteSpace(input.Note)) return Results.BadRequest("Descreva a lição aprendida.");
                if (!await db.Shelters.AnyAsync(s => s.Id == id)) return Results.NotFound();
                var item = new LessonLearned
                {
                    Id = Guid.NewGuid(),
                    ShelterId = id,
                    Kind = ShelterLifecycleService.NormalizeLessonKind(input.Kind),
                    Note = input.Note.Trim(),
                    CreatedAt = DateTime.Now
                };
                db.LessonsLearned.Add(item);
                await db.SaveChangesAsync();
                return Results.Ok(item);
            });

            api.MapGet("/abrigos/{id:guid}/vistoria", async (Guid id, ShelterInspectionService inspections) =>
            {
                try
                {
                    var inspection = await inspections.GetOrCreateAsync(id);
                    var shelter = await inspections.GetShelterAsync(id);
                    var evaluation = shelter == null ? null : ShelterInspectionService.ToEvaluationDto(inspections.Evaluate(shelter, inspection));
                    return Results.Ok(ShelterInspectionService.ToResponse(inspection, evaluation));
                }
                catch (Exception ex)
                {
                    return Results.BadRequest(ex.Message);
                }
            });

            api.MapPut("/abrigos/{id:guid}/vistoria", async (Guid id, InspectionWrite input, ShelterInspectionService inspections) =>
            {
                var result = await inspections.SaveAsync(id, input);
                if (!result.Ok || result.Inspection == null) return Results.BadRequest(result.Message);
                return Results.Ok(ShelterInspectionService.ToResponse(result.Inspection, result.Evaluation));
            });
        }
    }

    public record MemberWrite(string FullName, string? DocumentNumber, int? AgeYears, bool IsPcd, bool IsPregnant, bool IsLactating, bool IsInfant, bool IsAdolescent, bool HasChronicCondition, bool NeedsControlledMedication);
    public record AdmitRequest(string Name, bool ConsentRecorded, int PetCount, bool NeedsAccessibleArea, List<MemberWrite> Members);
    public record DischargeRequest(string? ExitPath, string? HousingDestination);
    public record KitLineWrite(Guid CatalogItemId, int Quantity);
    public record KitWrite(string Name, string? Purpose, List<KitLineWrite> Lines);
    public record DeliverKitRequest(Guid KitId, string FamilyName);
    public record TeamWrite(string FullName, string? Role);
    public record ShiftWrite(DateTime StartsAt, DateTime EndsAt);
    public record OccurrenceWrite(string? Kind, string Description);
    public record ReferralWrite(Guid? HouseholdMemberId, string Destination, string Reason);
    public record SearchWrite(string Query);
    public record DeactivateRequest(string? Lesson, string? Kind);
    public record LessonWrite(string Note, string? Kind);
}
