namespace RedeAbrigo.Models
{
    public class StockLot
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public Guid CatalogItemId { get; set; }
        public string LotCode { get; set; } = string.Empty;
        public DateTime? ExpiresOn { get; set; }
        public int Quantity { get; set; }

        public CatalogItem CatalogItem { get; set; } = null!;
    }

    public class InTransitShipment
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public string Origin { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public DateTime DispatchedAt { get; set; }
        public DateTime? ReceivedAt { get; set; }
    }

    public class TeamMember
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }

    public class ShiftAssignment
    {
        public Guid Id { get; set; }
        public Guid TeamMemberId { get; set; }
        public DateTime StartsAt { get; set; }
        public DateTime EndsAt { get; set; }

        public TeamMember TeamMember { get; set; } = null!;
    }

    public class FieldOccurrence
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime OccurredAt { get; set; }
    }

    public class Referral
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public Guid? HouseholdMemberId { get; set; }
        public string Destination { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public DateTime ReferredAt { get; set; }
    }

    public class PersonSearch
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public string Query { get; set; } = string.Empty;
        public DateTime SearchedAt { get; set; }
        public bool Reunified { get; set; }
    }
}
