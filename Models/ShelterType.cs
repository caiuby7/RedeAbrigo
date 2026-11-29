namespace RedeAbrigo.Models
{
    public class ShelterType
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Installation { get; set; } = "Fixa";
        public string Description { get; set; } = string.Empty;
    }
}
