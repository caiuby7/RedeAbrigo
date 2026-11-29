namespace RedeAbrigo.Models
{
    public class RiskArea
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Kind { get; set; } = "Alagamento";
        public string GeoJson { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
    }
}
