namespace RedeAbrigo.Models
{
    public class CatalogItem
    {
        public Guid Id { get; set; }
        public string Barcode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Unit { get; set; } = "un";
        public string Category { get; set; } = string.Empty;
        public int DefaultScanQuantity { get; set; } = 1;
    }
}
