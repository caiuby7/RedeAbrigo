namespace RedeAbrigo.Models
{
    public class ShelterProfile
    {
        public Guid ShelterId { get; set; }
        public int AreaSquareMeters { get; set; }
        public int Toilets { get; set; }
        public DateTime ActivatedAt { get; set; }
        public bool HasFoodService { get; set; }
        public bool HasHealthService { get; set; }
        public bool IsAccessible { get; set; }
        public bool HasPsychosocialSupport { get; set; }
        public ShelterKind Kind { get; set; } = ShelterKind.School;
        public bool IsRiskArea { get; set; }
        public bool IsPreApproved { get; set; }
        public decimal SquareMetersPerPerson { get; set; } = 3.5m;
        public int PlanningDays { get; set; } = 7;
        public int? ManualCapacity { get; set; }
        public string? CapacityJustification { get; set; }
        public int AccessibleBeds { get; set; }
        public int PetSpaces { get; set; }
        public string? ContingencyNote { get; set; }
        public string? CoeContact { get; set; }
        public string? IntermunicipalNote { get; set; }
        public DateTime? EventStartedAt { get; set; }
        public DateTime? PlannedDeactivationAt { get; set; }
        public DateTime? FirstAdmissionAt { get; set; }
        public DateTime? DeactivatedAt { get; set; }
        public int ActivationTargetHours { get; set; } = 48;
        public bool HasPotableWater { get; set; }
        public bool HasPower { get; set; }
        public bool HasSanitation { get; set; }
        public bool HasPrivacy { get; set; }
        public bool HasSecurity { get; set; }
        public bool HasCommunityBoard { get; set; }

        public Shelter Shelter { get; set; } = null!;
    }
}
