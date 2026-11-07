using Microsoft.EntityFrameworkCore;
using RedeAbrigo.Models;
using System.IO;

namespace RedeAbrigo.Data
{
    public class RedeAbrigoDbContext : DbContext
    {
        public DbSet<Shelter> Shelters { get; set; }
        public DbSet<FamilyMember> FamilyMembers { get; set; }
        public DbSet<InventoryItem> InventoryItems { get; set; }
        public DbSet<SyncQueue> SyncQueues { get; set; }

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
            });
        }
    }
}
