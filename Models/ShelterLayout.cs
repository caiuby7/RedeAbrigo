namespace RedeAbrigo.Models
{
    public class ShelterLayout
    {
        public Guid ShelterId { get; set; }
        public int RoomReception { get; set; }
        public int RoomDormitory { get; set; }
        public int RoomDining { get; set; }
        public int RoomHealth { get; set; }
        public int RoomStorage { get; set; }
        public int RoomRecreation { get; set; }
        public int Showers { get; set; }
        public int Sinks { get; set; }
        public int Infants { get; set; }
        public bool IsAccessible { get; set; }
        public bool HasVentilation { get; set; }
        public bool HasPotableWater { get; set; }
        public bool HasPower { get; set; }
        public bool KeepsFamiliesTogether { get; set; }
        public bool HasReducedMobility { get; set; }
        public bool HasHealthIsolation { get; set; }
        public bool HasSecurityLighting { get; set; }

        public Shelter Shelter { get; set; } = null!;
    }
}
