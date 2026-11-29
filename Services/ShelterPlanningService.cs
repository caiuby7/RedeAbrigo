using RedeAbrigo.Models;

namespace RedeAbrigo.Services
{
    public sealed class PlanningStandards
    {
        public decimal SquareMetersPerPerson { get; init; } = 3.5m;
        public decimal WaterLitersPerPersonPerDay { get; init; } = 15m;
        public int PeoplePerToilet { get; init; } = 20;
        public int PeoplePerSink { get; init; } = 10;
        public int PeoplePerShower { get; init; } = 25;
        public int PlanningDays { get; init; } = 7;
        public int MattressesPerPerson { get; init; } = 1;
        public int BlanketsPerPerson { get; init; } = 1;
        public int HygieneKitsPerPerson { get; init; } = 1;
        public int FoodBasketsPerPerson { get; init; } = 1;
        public decimal OvercrowdingAlertRatio { get; init; } = 0.85m;
    }

    public sealed class PlanningInput
    {
        public decimal AreaSquareMeters { get; init; }
        public int Occupancy { get; init; }
        public int? ManualCapacity { get; init; }
        public string? CapacityJustification { get; init; }
        public PlanningStandards? Standards { get; init; }
    }

    public sealed class ShelterPlan
    {
        public int EstimatedCapacity { get; init; }
        public int AppliedCapacity { get; init; }
        public bool CapacityWasAdjusted { get; init; }
        public string? AdjustmentJustification { get; init; }
        public int ToiletsNeeded { get; init; }
        public decimal WaterLitersNeeded { get; init; }
        public int MattressesNeeded { get; init; }
        public int BlanketsNeeded { get; init; }
        public int HygieneKitsNeeded { get; init; }
        public int FoodBasketsNeeded { get; init; }
        public int Occupancy { get; init; }
        public int Vacancies { get; init; }
        public bool NearOvercrowding { get; init; }
        public bool Overcrowded { get; init; }
        public decimal SquareMetersPerPerson { get; init; }
        public int PlanningDays { get; init; }
    }

    public static class ShelterPlanningService
    {
        public static ShelterPlan Calculate(PlanningInput input)
        {
            var standards = input.Standards ?? new PlanningStandards();
            if (input.AreaSquareMeters < 0)
                throw new ArgumentOutOfRangeException(nameof(input), "A área do abrigo não pode ser negativa.");
            if (input.Occupancy < 0)
                throw new ArgumentOutOfRangeException(nameof(input), "A ocupação não pode ser negativa.");
            if (standards.SquareMetersPerPerson <= 0 || standards.PlanningDays <= 0 || standards.PeoplePerToilet <= 0)
                throw new ArgumentOutOfRangeException(nameof(input), "A área mínima por pessoa, o ciclo e a referência de banheiros precisam ser maiores que zero.");

            var estimated = (int)Math.Floor(input.AreaSquareMeters / standards.SquareMetersPerPerson);
            var adjusted = input.ManualCapacity.HasValue && input.ManualCapacity.Value != estimated;
            if (adjusted && string.IsNullOrWhiteSpace(input.CapacityJustification))
                throw new ArgumentException("Ajuste manual da capacidade exige justificativa do gestor.");
            if (input.ManualCapacity is < 0)
                throw new ArgumentOutOfRangeException(nameof(input), "A capacidade ajustada não pode ser negativa.");

            var applied = input.ManualCapacity ?? estimated;
            var toilets = applied == 0 ? 0 : (int)Math.Ceiling(applied / (decimal)standards.PeoplePerToilet);
            var alertAt = (int)Math.Ceiling(applied * standards.OvercrowdingAlertRatio);

            return new ShelterPlan
            {
                EstimatedCapacity = estimated,
                AppliedCapacity = applied,
                CapacityWasAdjusted = adjusted,
                AdjustmentJustification = adjusted ? input.CapacityJustification?.Trim() : null,
                ToiletsNeeded = toilets,
                WaterLitersNeeded = applied * standards.WaterLitersPerPersonPerDay * standards.PlanningDays,
                MattressesNeeded = applied * standards.MattressesPerPerson,
                BlanketsNeeded = applied * standards.BlanketsPerPerson,
                HygieneKitsNeeded = applied * standards.HygieneKitsPerPerson,
                FoodBasketsNeeded = applied * standards.FoodBasketsPerPerson,
                Occupancy = input.Occupancy,
                Vacancies = Math.Max(0, applied - input.Occupancy),
                Overcrowded = input.Occupancy > applied,
                NearOvercrowding = applied > 0 && input.Occupancy >= alertAt && input.Occupancy <= applied,
                SquareMetersPerPerson = standards.SquareMetersPerPerson,
                PlanningDays = standards.PlanningDays
            };
        }

        public static void Apply(Shelter shelter, ShelterProfile profile)
        {
            var plan = Calculate(new PlanningInput
            {
                AreaSquareMeters = profile.AreaSquareMeters,
                Occupancy = shelter.CurrentOccupancy,
                ManualCapacity = profile.ManualCapacity,
                CapacityJustification = profile.CapacityJustification,
                Standards = new PlanningStandards
                {
                    SquareMetersPerPerson = profile.SquareMetersPerPerson,
                    PlanningDays = profile.PlanningDays
                }
            });
            shelter.MaxCapacity = plan.AppliedCapacity;
        }

        public static ShelterDimension Dimension(DimensionInput input)
        {
            var plan = Calculate(input.Planning);
            var standards = input.Planning.Standards ?? new PlanningStandards();
            if (standards.PeoplePerSink <= 0 || standards.PeoplePerShower <= 0)
                throw new ArgumentOutOfRangeException(nameof(input), "As referências de lavatório e chuveiro precisam ser maiores que zero.");
            if (input.Infants < 0 || input.ToiletsOnSite < 0 || input.SinksOnSite < 0 || input.ShowersOnSite < 0)
                throw new ArgumentOutOfRangeException(nameof(input), "As quantidades do abrigo não podem ser negativas.");

            var people = plan.AppliedCapacity;
            var sinksNeeded = people == 0 ? 0 : (int)Math.Ceiling(people / (decimal)standards.PeoplePerSink);
            var showersNeeded = people == 0 ? 0 : (int)Math.Ceiling(people / (decimal)standards.PeoplePerShower);
            var lines = new List<DimensionLine>
            {
                Line("Capacidade", "Pessoas", people, input.Planning.Occupancy),
                Line("Sanitário", "Sanitários", plan.ToiletsNeeded, input.ToiletsOnSite),
                Line("Sanitário", "Lavatórios", sinksNeeded, input.SinksOnSite),
                Line("Sanitário", "Chuveiros", showersNeeded, input.ShowersOnSite),
                Line("Móvel", "Colchonetes", plan.MattressesNeeded, input.MattressesOnHand),
                Line("Móvel", "Cobertores", plan.BlanketsNeeded, input.BlanketsOnHand),
                Line("Móvel", "Berços", input.Infants, 0),
                Line("Móvel", "Mesas de refeitório", people == 0 ? 0 : (int)Math.Ceiling(people / 8m), 0),
                Line("Móvel", "Cadeiras", people, 0),
                Line("Móvel", "Biombos de privacidade", people == 0 ? 0 : (int)Math.Ceiling(people / 4m), 0),
                Line("Maquinário", "Gerador ou nobreak", input.HasPower ? 0 : 1, input.HasPower ? 1 : 0),
                Line("Maquinário", "Reservatório ou bomba de água", input.HasPotableWater ? 0 : 1, input.HasPotableWater ? 1 : 0),
                Line("Maquinário", "Iluminação de segurança", input.HasSecurityLighting ? 0 : 1, input.HasSecurityLighting ? 1 : 0),
                Line("Insumo", "Água potável (L)", plan.WaterLitersNeeded, input.WaterLitersOnHand),
                Line("Insumo", "Cestas de alimento", plan.FoodBasketsNeeded, input.FoodBasketsOnHand),
                Line("Insumo", "Kits de higiene", plan.HygieneKitsNeeded, input.HygieneKitsOnHand)
            };

            return new ShelterDimension
            {
                Plan = plan,
                SinksNeeded = sinksNeeded,
                ShowersNeeded = showersNeeded,
                Lines = lines
            };
        }

        private static DimensionLine Line(string group, string item, decimal needed, decimal onHand) => new()
        {
            Group = group,
            Item = item,
            Needed = needed,
            OnHand = onHand,
            Shortfall = Math.Max(0, needed - onHand)
        };
    }

    public sealed class DimensionInput
    {
        public PlanningInput Planning { get; init; } = new();
        public int ToiletsOnSite { get; init; }
        public int SinksOnSite { get; init; }
        public int ShowersOnSite { get; init; }
        public int Infants { get; init; }
        public bool HasPower { get; init; }
        public bool HasPotableWater { get; init; }
        public bool HasSecurityLighting { get; init; }
        public decimal WaterLitersOnHand { get; init; }
        public int MattressesOnHand { get; init; }
        public int BlanketsOnHand { get; init; }
        public int HygieneKitsOnHand { get; init; }
        public int FoodBasketsOnHand { get; init; }
    }

    public sealed class DimensionLine
    {
        public string Group { get; init; } = string.Empty;
        public string Item { get; init; } = string.Empty;
        public decimal Needed { get; init; }
        public decimal OnHand { get; init; }
        public decimal Shortfall { get; init; }
    }

    public sealed class ShelterDimension
    {
        public ShelterPlan Plan { get; init; } = null!;
        public int SinksNeeded { get; init; }
        public int ShowersNeeded { get; init; }
        public IReadOnlyList<DimensionLine> Lines { get; init; } = Array.Empty<DimensionLine>();
    }
}
