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

        // Relacionamentos
        public ICollection<FamilyMember> FamilyMembers { get; set; } = new List<FamilyMember>();
        public ICollection<InventoryItem> InventoryItems { get; set; } = new List<InventoryItem>();
    }
}
