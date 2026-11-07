using System;

namespace RedeAbrigo.Models
{
    public class FamilyMember
    {
        public Guid Id { get; set; }
        public Guid ShelterId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string DocumentNumber { get; set; } = string.Empty; // CPF/RG
        public bool IsHeadOfFamily { get; set; }
        
        /// <summary>
        /// JSON ou lista serializada de tags ex: "Lactante, Idoso, Insulina"
        /// </summary>
        public string SpecialNeeds { get; set; } = string.Empty;
        
        public DateTime CheckInDate { get; set; }
        public DateTime? CheckOutDate { get; set; }
        public MemberStatus Status { get; set; }

        // Navegação
        public Shelter Shelter { get; set; } = null!;
    }
}
