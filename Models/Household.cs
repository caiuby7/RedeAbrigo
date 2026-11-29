namespace RedeAbrigo.Models
{
    public class Household
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ExitPath { get; set; } = "Ainda no abrigo";
        /// <summary>RetornoMoradia | AluguelSocial | Reassentamento | Transferencia | AindaAguardando</summary>
        public string HousingDestination { get; set; } = "AindaAguardando";
        public DateTime AdmittedAt { get; set; }
        public DateTime? LeftAt { get; set; }
        public bool ConsentRecorded { get; set; }
        public int PetCount { get; set; }
        public bool NeedsAccessibleArea { get; set; }
        public Guid? TransferredToShelterId { get; set; }

        public Shelter Shelter { get; set; } = null!;
        public ICollection<HouseholdMember> Members { get; set; } = new List<HouseholdMember>();
    }

    public class HouseholdMember
    {
        public Guid Id { get; set; }
        public Guid HouseholdId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string? DocumentNumber { get; set; }
        public int? AgeYears { get; set; }
        public bool IsPcd { get; set; }
        public bool IsPregnant { get; set; }
        public bool IsLactating { get; set; }
        public bool IsInfant { get; set; }
        public bool IsAdolescent { get; set; }
        public bool HasChronicCondition { get; set; }
        public bool NeedsControlledMedication { get; set; }
        public string PrioritySummary { get; set; } = string.Empty;

        public Household Household { get; set; } = null!;
    }
}
