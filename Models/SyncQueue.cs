using System;

namespace RedeAbrigo.Models
{
    public class SyncQueue
    {
        public Guid Id { get; set; }
        public string EntityName { get; set; } = string.Empty; // Ex: FamilyMember, InventoryItem
        public Guid EntityId { get; set; }
        public OperationType OperationType { get; set; }
        public string PayloadJson { get; set; } = string.Empty; // Dados serializados da alteração
        public DateTime CreatedAt { get; set; }
        public int Attempts { get; set; }
        public SyncStatus Status { get; set; }
        public string? IdempotencyKey { get; set; }
        public SyncChannel Channel { get; set; } = SyncChannel.LocalHub;
        public string DeviceId { get; set; } = "local-tablet";
    }
}
