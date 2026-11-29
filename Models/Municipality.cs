namespace RedeAbrigo.Models
{
    public class Municipality
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "Pinhais";
        public string State { get; set; } = "PR";
        public decimal SquareMetersPerPerson { get; set; } = 3.5m;
        public int PlanningDays { get; set; } = 7;
        public int PeoplePerSink { get; set; } = 10;
        public int PeoplePerToilet { get; set; } = 20;
        public int PeoplePerShower { get; set; } = 25;
        public decimal WaterLitersPerPersonPerDay { get; set; } = 15m;
    }
}
