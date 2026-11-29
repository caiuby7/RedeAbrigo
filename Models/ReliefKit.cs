namespace RedeAbrigo.Models
{
    public class ReliefKit
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public ICollection<ReliefKitLine> Lines { get; set; } = new List<ReliefKitLine>();
    }

    public class ReliefKitLine
    {
        public Guid Id { get; set; }
        public Guid KitId { get; set; }
        public Guid CatalogItemId { get; set; }
        public int Quantity { get; set; }

        public ReliefKit Kit { get; set; } = null!;
        public CatalogItem CatalogItem { get; set; } = null!;
    }
}
