namespace RedeAbrigo.Models
{
    public class StockBalance
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public Guid CatalogItemId { get; set; }
        public int Quantity { get; set; }
        public int MinimumThreshold { get; set; }

        public Shelter Shelter { get; set; } = null!;
        public CatalogItem CatalogItem { get; set; } = null!;
    }
}
