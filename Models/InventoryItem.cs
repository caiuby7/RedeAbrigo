using System;

namespace RedeAbrigo.Models
{
    public class InventoryItem
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public int QuantityAvailable { get; set; }
        public int MinimumThreshold { get; set; }

        // Navegação
        public Shelter Shelter { get; set; } = null!;
    }
}
