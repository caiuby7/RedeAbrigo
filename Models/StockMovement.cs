namespace RedeAbrigo.Models
{
    public class StockMovement
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public Guid CatalogItemId { get; set; }
        public int Quantity { get; set; }
        public bool IsInbound { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string PerformedBy { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        public CatalogItem CatalogItem { get; set; } = null!;
    }
}
