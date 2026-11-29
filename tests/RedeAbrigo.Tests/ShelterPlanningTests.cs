using Xunit;
using RedeAbrigo.Data;
using RedeAbrigo.Models;
using RedeAbrigo.Services;
using Microsoft.EntityFrameworkCore;

namespace RedeAbrigo.Tests
{
    public class ShelterPlanningTests
    {
        [Fact]
        public void AreaDe420MetrosCabe120PessoasECalculaOCiclo()
        {
            var plan = ShelterPlanningService.Calculate(new PlanningInput
            {
                AreaSquareMeters = 420
            });

            Assert.Equal(120, plan.EstimatedCapacity);
            Assert.Equal(120, plan.AppliedCapacity);
            Assert.False(plan.CapacityWasAdjusted);
            Assert.Equal(12600m, plan.WaterLitersNeeded);
            Assert.Equal(6, plan.ToiletsNeeded);
            Assert.Equal(120, plan.MattressesNeeded);
            Assert.Equal(120, plan.FoodBasketsNeeded);
            Assert.Equal(120, plan.Vacancies);
        }

        [Fact]
        public void DimensionamentoDe420IncluiSanitariosMoveisEInsumos()
        {
            var dimension = ShelterPlanningService.Dimension(new DimensionInput
            {
                Planning = new PlanningInput { AreaSquareMeters = 420 },
                ToiletsOnSite = 4,
                SinksOnSite = 2,
                ShowersOnSite = 1,
                Infants = 3,
                WaterLitersOnHand = 400,
                MattressesOnHand = 10
            });

            Assert.Equal(120, dimension.Plan.AppliedCapacity);
            Assert.Equal(12, dimension.SinksNeeded);
            Assert.Equal(5, dimension.ShowersNeeded);
            Assert.Equal(2, Shortfall(dimension, "Sanitários"));
            Assert.Equal(10, Shortfall(dimension, "Lavatórios"));
            Assert.Equal(4, Shortfall(dimension, "Chuveiros"));
            Assert.Equal(110, Shortfall(dimension, "Colchonetes"));
            Assert.Equal(3, Shortfall(dimension, "Berços"));
            Assert.Equal(15, Shortfall(dimension, "Mesas de refeitório"));
            Assert.Equal(30, Shortfall(dimension, "Biombos de privacidade"));
            Assert.Equal(12200m, Shortfall(dimension, "Água potável (L)"));
            Assert.Equal(1, Shortfall(dimension, "Gerador ou nobreak"));
            Assert.Equal(1, Shortfall(dimension, "Reservatório ou bomba de água"));
        }

        [Fact]
        public void ParametrosMunicipaisDePinhaisAlimentamODimensionamento()
        {
            var city = new Municipality
            {
                Name = "Pinhais",
                State = "PR",
                SquareMetersPerPerson = 3.5m,
                PlanningDays = 7,
                PeoplePerSink = 10,
                PeoplePerToilet = 20,
                PeoplePerShower = 25,
                WaterLitersPerPersonPerDay = 15m
            };
            var dimension = ShelterPlanningService.Dimension(new DimensionInput
            {
                Planning = new PlanningInput
                {
                    AreaSquareMeters = 420,
                    Standards = new PlanningStandards
                    {
                        SquareMetersPerPerson = city.SquareMetersPerPerson,
                        PlanningDays = city.PlanningDays,
                        PeoplePerSink = city.PeoplePerSink,
                        PeoplePerToilet = city.PeoplePerToilet,
                        PeoplePerShower = city.PeoplePerShower,
                        WaterLitersPerPersonPerDay = city.WaterLitersPerPersonPerDay
                    }
                }
            });

            Assert.Equal(120, dimension.Plan.AppliedCapacity);
            Assert.Equal(6, dimension.Plan.ToiletsNeeded);
            Assert.Equal(12, dimension.SinksNeeded);
            Assert.Equal(5, dimension.ShowersNeeded);
            Assert.Equal(12600m, dimension.Plan.WaterLitersNeeded);
            Assert.Equal(7, dimension.Plan.PlanningDays);
        }

        private static decimal Shortfall(ShelterDimension dimension, string item) =>
            Assert.Single(dimension.Lines, line => line.Item == item).Shortfall;

        [Fact]
        public void AreaQuebradaArredondaParaBaixo()
        {
            var plan = ShelterPlanningService.Calculate(new PlanningInput
            {
                AreaSquareMeters = 100
            });

            Assert.Equal(28, plan.EstimatedCapacity);
        }

        [Fact]
        public void AjusteManualSemJustificativaEhRecusado()
        {
            var error = Assert.Throws<ArgumentException>(() => ShelterPlanningService.Calculate(new PlanningInput
            {
                AreaSquareMeters = 420,
                ManualCapacity = 80
            }));

            Assert.Contains("justificativa", error.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void AjusteManualComJustificativaViraACapacidadeAplicada()
        {
            var plan = ShelterPlanningService.Calculate(new PlanningInput
            {
                AreaSquareMeters = 420,
                Occupancy = 70,
                ManualCapacity = 80,
                CapacityJustification = "Parte do ginásio ficou interditada."
            });

            Assert.True(plan.CapacityWasAdjusted);
            Assert.Equal(80, plan.AppliedCapacity);
            Assert.Equal(10, plan.Vacancies);
            Assert.True(plan.NearOvercrowding);
            Assert.False(plan.Overcrowded);
        }

        [Fact]
        public void OcupacaoAcimaDaCapacidadeMarcaSuperlotacao()
        {
            var plan = ShelterPlanningService.Calculate(new PlanningInput
            {
                AreaSquareMeters = 35,
                Occupancy = 12
            });

            Assert.Equal(10, plan.EstimatedCapacity);
            Assert.True(plan.Overcrowded);
            Assert.Equal(0, plan.Vacancies);
        }

        [Fact]
        public void RelatorioMostraAFaltaDeAguaEDeLeitoAcessivel()
        {
            var report = OperationalReportService.Build(new ShelterSnapshot
            {
                ShelterName = "Abrigo Central Esperança",
                AreaSquareMeters = 420,
                WaterLitersOnHand = 400,
                MattressesOnHand = 6,
                AccessibleBeds = 2,
                PcdPeople = 5,
                PendingSync = 3,
                FamiliesWithoutHousing = 1
            });

            var water = Assert.Single(report.Gaps, gap => gap.Item.StartsWith("Água"));
            Assert.Equal(12200m, water.Shortfall);
            var beds = Assert.Single(report.Gaps, gap => gap.Item == "Leitos acessíveis");
            Assert.Equal(3, beds.Shortfall);
            Assert.Contains("120", report.ToJson());
            Assert.Contains("Água potável (L)", report.ToCsv());
        }
    }

    public class ShelterInspectionTests
    {
        [Fact]
        public void ChecklistCriticoNaoConformeDeixaAbrigoNaoApto()
        {
            var service = new ShelterInspectionService(null!);
            var shelter = new Shelter { Id = Guid.NewGuid(), Name = "Ginásio", AreaM2 = 420, Toilets = 10, IsRiskArea = false };
            var inspection = new ShelterInspection
            {
                ShelterId = shelter.Id,
                BathroomsTotal = 10,
                ChecklistJson = Newtonsoft.Json.JsonConvert.SerializeObject(
                    ShelterInspectionService.DefaultChecklist().Select(i =>
                    {
                        i.Status = i.Critical ? nameof(ChecklistStatus.NaoConforme) : nameof(ChecklistStatus.Conforme);
                        return i;
                    }))
            };
            var evaluation = service.Evaluate(shelter, inspection);
            Assert.Equal(AptitudeStatus.NaoApto, evaluation.Aptitude);
            Assert.True(evaluation.CriticalNonCompliant > 0);
        }

        [Fact]
        public void ChecklistConformeEForaDeRiscoFicaApto()
        {
            var service = new ShelterInspectionService(null!);
            var shelter = new Shelter { Id = Guid.NewGuid(), Name = "Escola", AreaM2 = 420, Toilets = 10, IsRiskArea = false };
            var inspection = new ShelterInspection
            {
                ShelterId = shelter.Id,
                BathroomsTotal = 10,
                ChecklistJson = Newtonsoft.Json.JsonConvert.SerializeObject(
                    ShelterInspectionService.DefaultChecklist().Select(i =>
                    {
                        i.Status = nameof(ChecklistStatus.Conforme);
                        return i;
                    }))
            };
            var evaluation = service.Evaluate(shelter, inspection);
            Assert.Equal(AptitudeStatus.Apto, evaluation.Aptitude);
            Assert.Equal(120, evaluation.EstimatedCapacity);
            Assert.Equal(0, evaluation.ToiletsGap);
        }
    }

    public class SyncQueueTests
    {
        [Fact]
        public async Task AMesmaChaveNaoEntraDuasVezesENaoSincronizaDuasVezes()
        {
            var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
            connection.Open();
            var options = new DbContextOptionsBuilder<RedeAbrigoDbContext>().UseSqlite(connection).Options;
            await using var context = new RedeAbrigoDbContext(options);
            await context.Database.EnsureCreatedAsync();
            var sync = new SyncService(context) { NetworkDelay = TimeSpan.Zero };
            var entityId = Guid.NewGuid();

            Assert.True(sync.TryEnqueue("FamilyMember", entityId, OperationType.Create, "{}", "familia:1:acolher"));
            await context.SaveChangesAsync();
            Assert.False(sync.TryEnqueue("FamilyMember", entityId, OperationType.Create, "{}", "familia:1:acolher"));

            await sync.ProcessSyncQueueAsync();

            var item = await context.SyncQueues.SingleAsync();
            Assert.Equal(SyncStatus.Synced, item.Status);
            Assert.Equal(1, item.Attempts);
            Assert.False(sync.TryEnqueue("FamilyMember", entityId, OperationType.Create, "{}", "familia:1:acolher"));
        }
    }
}
