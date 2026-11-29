namespace RedeAbrigo.Models
{
    public class AccessProfile
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool CanManageUsers { get; set; }
        public bool CanManageMunicipality { get; set; }
        public bool CanManageShelters { get; set; }
        public bool CanManageSupporters { get; set; }
        public bool CanManageSupplies { get; set; }
        public bool CanManageStock { get; set; }
        public bool CanUseField { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class AppUser
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Login { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string Organ { get; set; } = "Defesa Civil";
        public Guid AccessProfileId { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public AccessProfile? AccessProfile { get; set; }
    }

    public class AuthSession
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string Token { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime ExpiresAt { get; set; }

        public AppUser? User { get; set; }
    }
}
