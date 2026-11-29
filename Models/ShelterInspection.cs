namespace RedeAbrigo.Models
{
    public class ShelterInspection
    {
        public Guid ShelterId { get; set; }
        public string ContingencyPlanRef { get; set; } = string.Empty;
        public string ActorsJson { get; set; } = "[]";
        public string ChecklistJson { get; set; } = "[]";
        public AptitudeStatus Aptitude { get; set; } = AptitudeStatus.Pendente;
        public string Summary { get; set; } = string.Empty;
        public DateTime? InspectedAt { get; set; }
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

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
        public string GasType { get; set; } = "NaoInformado";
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

        public Shelter Shelter { get; set; } = null!;
    }

    public class InspectionChecklistItem
    {
        public string Code { get; set; } = string.Empty;
        public string Area { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Status { get; set; } = nameof(ChecklistStatus.Pendente);
        public string? Notes { get; set; }
        public bool Critical { get; set; }
    }

    public class InspectionActor
    {
        public string Organ { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }
}
