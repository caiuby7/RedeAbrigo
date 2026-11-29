using System;
using System.Collections.Generic;

namespace RedeAbrigo.Models
{
    public class Shelter
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int MaxCapacity { get; set; }
        public int CurrentOccupancy { get; set; }
        public bool IsSynced { get; set; }
        public Guid? ShelterTypeId { get; set; }
        public ShelterPhase Phase { get; set; } = ShelterPhase.PreCadastro;
        public string Address { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string District { get; set; } = string.Empty;
        public string ResponsibleName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public decimal AreaM2 { get; set; }
        public int Toilets { get; set; }
        public bool IsRiskArea { get; set; }
        public string Notes { get; set; } = string.Empty;
        public string? CapacityJustification { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? FloorPlanPath { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public ShelterType? ShelterType { get; set; }

        // Relacionamentos
        public ICollection<FamilyMember> FamilyMembers { get; set; } = new List<FamilyMember>();
        public ICollection<InventoryItem> InventoryItems { get; set; } = new List<InventoryItem>();
    }
}
