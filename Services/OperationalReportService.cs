using System.Globalization;
using System.Text;
using System.Text.Json;

namespace RedeAbrigo.Services
{
    public sealed class ShelterSnapshot
    {
        public string ShelterName { get; init; } = string.Empty;
        public decimal AreaSquareMeters { get; init; }
        public int Occupancy { get; init; }
        public int? ManualCapacity { get; init; }
        public string? CapacityJustification { get; init; }
        public int ToiletsAvailable { get; init; }
        public int AccessibleBeds { get; init; }
        public int PetSpaces { get; init; }
        public int PcdPeople { get; init; }
        public int PetsAdmitted { get; init; }
        public decimal WaterLitersOnHand { get; init; }
        public int MattressesOnHand { get; init; }
        public int BlanketsOnHand { get; init; }
        public int HygieneKitsOnHand { get; init; }
        public int FoodBasketsOnHand { get; init; }
        public int FamiliesWithoutHousing { get; init; }
        public int PendingSync { get; init; }
        public int ServicesActive { get; init; }
        public int ServicesTracked { get; init; } = 4;
        public PlanningStandards? Standards { get; init; }
    }

    public sealed class SupplyGap
    {
        public string Item { get; init; } = string.Empty;
        public decimal Needed { get; init; }
        public decimal OnHand { get; init; }
        public decimal Shortfall { get; init; }
    }

    public sealed class OperationalReport
    {
        public ShelterPlan Plan { get; init; } = null!;
        public IReadOnlyList<SupplyGap> Gaps { get; init; } = Array.Empty<SupplyGap>();
        public string ExecutiveSummary { get; init; } = string.Empty;

        public string ToJson()
        {
            return JsonSerializer.Serialize(new
            {
                resumo = ExecutiveSummary,
                capacidadeEstimada = Plan.EstimatedCapacity,
                capacidadeAplicada = Plan.AppliedCapacity,
                ocupacao = Plan.Occupancy,
                vagas = Plan.Vacancies,
                superlotado = Plan.Overcrowded,
                faltas = Gaps.Where(gap => gap.Shortfall > 0).Select(gap => new
                {
                    item = gap.Item,
                    necessario = gap.Needed,
                    saldo = gap.OnHand,
                    falta = gap.Shortfall
                })
            }, new JsonSerializerOptions { WriteIndented = true });
        }

        public string ToCsv()
        {
            var culture = CultureInfo.GetCultureInfo("pt-BR");
            var builder = new StringBuilder();
            builder.AppendLine("item;necessario;saldo;falta");
            foreach (var gap in Gaps)
            {
                builder.Append(gap.Item).Append(';')
                    .Append(gap.Needed.ToString(culture)).Append(';')
                    .Append(gap.OnHand.ToString(culture)).Append(';')
                    .Append(gap.Shortfall.ToString(culture)).AppendLine();
            }
            return builder.ToString();
        }
    }

    public static class OperationalReportService
    {
        public static OperationalReport Build(ShelterSnapshot snapshot)
        {
            var plan = ShelterPlanningService.Calculate(new PlanningInput
            {
                AreaSquareMeters = snapshot.AreaSquareMeters,
                Occupancy = snapshot.Occupancy,
                ManualCapacity = snapshot.ManualCapacity,
                CapacityJustification = snapshot.CapacityJustification,
                Standards = snapshot.Standards
            });

            var gaps = new List<SupplyGap>
            {
                Gap("Água potável (L)", plan.WaterLitersNeeded, snapshot.WaterLitersOnHand),
                Gap("Colchonetes", plan.MattressesNeeded, snapshot.MattressesOnHand),
                Gap("Cobertores", plan.BlanketsNeeded, snapshot.BlanketsOnHand),
                Gap("Kits de higiene", plan.HygieneKitsNeeded, snapshot.HygieneKitsOnHand),
                Gap("Cestas de 7 dias", plan.FoodBasketsNeeded, snapshot.FoodBasketsOnHand),
                Gap("Banheiros", plan.ToiletsNeeded, snapshot.ToiletsAvailable),
                Gap("Leitos acessíveis", snapshot.PcdPeople, snapshot.AccessibleBeds),
                Gap("Vagas para pets", snapshot.PetsAdmitted, snapshot.PetSpaces)
            };

            var missing = gaps.Count(gap => gap.Shortfall > 0);
            var summary = $"{snapshot.ShelterName}: {plan.Occupancy} de {plan.AppliedCapacity} pessoas. " +
                          $"Estimativa pela área: {plan.EstimatedCapacity}. " +
                          $"{missing} itens abaixo da necessidade do ciclo de {plan.PlanningDays} dias. " +
                          $"{snapshot.FamiliesWithoutHousing} famílias sem destino de moradia. " +
                          $"{snapshot.PendingSync} registros ainda na fila do tablet. " +
                          $"{snapshot.ServicesActive} de {snapshot.ServicesTracked} serviços ativos.";

            return new OperationalReport
            {
                Plan = plan,
                Gaps = gaps,
                ExecutiveSummary = summary
            };
        }

        private static SupplyGap Gap(string item, decimal needed, decimal onHand)
        {
            return new SupplyGap
            {
                Item = item,
                Needed = needed,
                OnHand = onHand,
                Shortfall = Math.Max(0, needed - onHand)
            };
        }
    }
}
