namespace RedeAbrigo.Models
{
    public class Supporter
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string ContactName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string SupportOffered { get; set; } = string.Empty;
    }

    public class ShelterSupporterLink
    {
        public Guid ShelterId { get; set; }
        public Guid SupporterId { get; set; }

        public Shelter Shelter { get; set; } = null!;
        public Supporter Supporter { get; set; } = null!;
    }
}
