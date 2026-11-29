using Microsoft.EntityFrameworkCore;
using RedeAbrigo.Models;
using System.IO;

namespace RedeAbrigo.Data
{
    public class RedeAbrigoDbContext : DbContext
    {
        public DbSet<Shelter> Shelters { get; set; }
        public DbSet<RiskArea> RiskAreas { get; set; }
        public DbSet<ShelterInspection> ShelterInspections { get; set; }
        public DbSet<Municipality> Municipalities { get; set; }
        public DbSet<ShelterLayout> ShelterLayouts { get; set; }
        public DbSet<AccessProfile> AccessProfiles { get; set; }
        public DbSet<AppUser> Users { get; set; }
        public DbSet<AuthSession> AuthSessions { get; set; }
        public DbSet<ShelterType> ShelterTypes { get; set; }
        public DbSet<Supporter> Supporters { get; set; }
        public DbSet<ShelterSupporterLink> ShelterSupporters { get; set; }
        public DbSet<FamilyMember> FamilyMembers { get; set; }
        public DbSet<InventoryItem> InventoryItems { get; set; }
        public DbSet<SyncQueue> SyncQueues { get; set; }
        public DbSet<CatalogItem> CatalogItems { get; set; }
        public DbSet<StockBalance> StockBalances { get; set; }
        public DbSet<StockMovement> StockMovements { get; set; }
        public DbSet<ReliefKit> ReliefKits { get; set; }
        public DbSet<ReliefKitLine> ReliefKitLines { get; set; }
        public DbSet<KitDelivery> KitDeliveries { get; set; }
        public DbSet<Household> Households { get; set; }
        public DbSet<HouseholdMember> HouseholdMembers { get; set; }
        public DbSet<ShelterProfile> ShelterProfiles { get; set; }
        public DbSet<LessonLearned> LessonsLearned { get; set; }
        public DbSet<StockLot> StockLots { get; set; }
        public DbSet<InTransitShipment> InTransitShipments { get; set; }
        public DbSet<TeamMember> TeamMembers { get; set; }
        public DbSet<ShiftAssignment> ShiftAssignments { get; set; }
        public DbSet<FieldOccurrence> FieldOccurrences { get; set; }
        public DbSet<Referral> Referrals { get; set; }
        public DbSet<PersonSearch> PersonSearches { get; set; }

        public RedeAbrigoDbContext(DbContextOptions<RedeAbrigoDbContext> options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configuração de Shelter
            modelBuilder.Entity<Shelter>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.HasOne(e => e.ShelterType)
                      .WithMany()
                      .HasForeignKey(e => e.ShelterTypeId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Municipality>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.Property(e => e.State).IsRequired();
            });

            modelBuilder.Entity<ShelterLayout>(entity =>
            {
                entity.HasKey(e => e.ShelterId);
                entity.HasOne(e => e.Shelter)
                      .WithOne()
                      .HasForeignKey<ShelterLayout>(e => e.ShelterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AccessProfile>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
            });

            modelBuilder.Entity<AppUser>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.Property(e => e.Login).IsRequired();
                entity.HasIndex(e => e.Login).IsUnique();
                entity.HasOne(e => e.AccessProfile)
                      .WithMany()
                      .HasForeignKey(e => e.AccessProfileId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AuthSession>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Token).IsRequired();
                entity.HasIndex(e => e.Token).IsUnique();
                entity.HasOne(e => e.User)
                      .WithMany()
                      .HasForeignKey(e => e.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ShelterType>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.Property(e => e.Installation).IsRequired();
            });

            modelBuilder.Entity<Supporter>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.Property(e => e.Kind).IsRequired();
            });

            modelBuilder.Entity<ShelterSupporterLink>(entity =>
            {
                entity.HasKey(e => new { e.ShelterId, e.SupporterId });
                entity.HasOne(e => e.Shelter)
                      .WithMany()
                      .HasForeignKey(e => e.ShelterId)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Supporter)
                      .WithMany()
                      .HasForeignKey(e => e.SupporterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // Configuração de FamilyMember
            modelBuilder.Entity<FamilyMember>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.FullName).IsRequired();
                
                // Índice Único para DocumentNumber
                entity.HasIndex(e => e.DocumentNumber)
                      .IsUnique();

                // Relacionamento com Shelter
                entity.HasOne(d => d.Shelter)
                      .WithMany(p => p.FamilyMembers)
                      .HasForeignKey(d => d.ShelterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // Configuração de InventoryItem
            modelBuilder.Entity<InventoryItem>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ItemName).IsRequired();

                // Relacionamento com Shelter
                entity.HasOne(d => d.Shelter)
                      .WithMany(p => p.InventoryItems)
                      .HasForeignKey(d => d.ShelterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // Configuração de SyncQueue
            modelBuilder.Entity<SyncQueue>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.EntityName).IsRequired();
                entity.Property(e => e.PayloadJson).IsRequired();
                entity.HasIndex(e => e.IdempotencyKey).IsUnique();
            });

            modelBuilder.Entity<StockLot>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.LotCode).IsRequired();
                entity.HasOne(e => e.CatalogItem)
                      .WithMany()
                      .HasForeignKey(e => e.CatalogItemId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<InTransitShipment>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Description).IsRequired();
            });

            modelBuilder.Entity<TeamMember>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.FullName).IsRequired();
                entity.Property(e => e.Role).IsRequired();
            });

            modelBuilder.Entity<ShiftAssignment>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasOne(e => e.TeamMember)
                      .WithMany()
                      .HasForeignKey(e => e.TeamMemberId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<FieldOccurrence>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Description).IsRequired();
            });

            modelBuilder.Entity<Referral>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Destination).IsRequired();
                entity.Property(e => e.Reason).IsRequired();
            });

            modelBuilder.Entity<PersonSearch>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Query).IsRequired();
            });

            modelBuilder.Entity<CatalogItem>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.Property(e => e.Barcode).IsRequired();
                entity.HasIndex(e => e.Barcode).IsUnique();
            });

            modelBuilder.Entity<StockBalance>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => new { e.ShelterId, e.CatalogItemId }).IsUnique();
                entity.HasOne(e => e.Shelter)
                      .WithMany()
                      .HasForeignKey(e => e.ShelterId)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.CatalogItem)
                      .WithMany()
                      .HasForeignKey(e => e.CatalogItemId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<StockMovement>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Reason).IsRequired();
                entity.HasOne(e => e.CatalogItem)
                      .WithMany()
                      .HasForeignKey(e => e.CatalogItemId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ReliefKit>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
            });

            modelBuilder.Entity<ReliefKitLine>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasOne(e => e.Kit)
                      .WithMany(k => k.Lines)
                      .HasForeignKey(e => e.KitId)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.CatalogItem)
                      .WithMany()
                      .HasForeignKey(e => e.CatalogItemId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<KitDelivery>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.FamilyName).IsRequired();
                entity.HasOne(e => e.Kit)
                      .WithMany()
                      .HasForeignKey(e => e.KitId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Household>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.HasOne(e => e.Shelter)
                      .WithMany()
                      .HasForeignKey(e => e.ShelterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<HouseholdMember>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.FullName).IsRequired();
                entity.HasOne(e => e.Household)
                      .WithMany(h => h.Members)
                      .HasForeignKey(e => e.HouseholdId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ShelterProfile>(entity =>
            {
                entity.HasKey(e => e.ShelterId);
                entity.HasOne(e => e.Shelter)
                      .WithOne()
                      .HasForeignKey<ShelterProfile>(e => e.ShelterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<LessonLearned>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Note).IsRequired();
            });

            modelBuilder.Entity<RiskArea>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.Property(e => e.Kind).IsRequired();
                entity.Property(e => e.GeoJson).IsRequired();
            });

            modelBuilder.Entity<ShelterInspection>(entity =>
            {
                entity.HasKey(e => e.ShelterId);
                entity.HasOne(e => e.Shelter)
                      .WithOne()
                      .HasForeignKey<ShelterInspection>(e => e.ShelterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}
