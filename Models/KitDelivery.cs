namespace RedeAbrigo.Models
{
    public class KitDelivery
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public Guid KitId { get; set; }
        public string FamilyName { get; set; } = string.Empty;
        public DateTime DeliveredAt { get; set; }

        public ReliefKit Kit { get; set; } = null!;
    }
}
