using Microsoft.EntityFrameworkCore;
using RedeAbrigo.Models;
using RedeAbrigo.Services;

namespace RedeAbrigo.Data
{
    public static class ReferenceData
    {
        public static async Task SeedAsync(RedeAbrigoDbContext db)
        {
            await SeedAccessAsync(db);

            if (!await db.ShelterTypes.AnyAsync())
            {
                db.ShelterTypes.AddRange(
                    Type("Escola", "Fixa", "Edificação pública adaptada. A Defesa Civil e o SUAS recomendam combinar o uso com a Secretaria de Educação, porque a escola precisa voltar à rotina."),
                    Type("Ginásio ou quadra coberta", "Fixa", "Espaço esportivo coberto, comum em planos de contingência municipais."),
                    Type("Clube", "Fixa", "Instalação privada cedida, tratada como recurso da sociedade civil."),
                    Type("Igreja ou salão comunitário", "Fixa", "Salão paroquial ou comunitário. No SUAS, a unidade do CRAS, CREAS e Centro POP não deve virar abrigo."),
                    Type("Hotel ou pousada", "Fixa", "Edificação privada adaptada para habitação temporária."),
                    Type("Quartel ou galpão", "Fixa", "Galpão, quartel ou pátio coberto já existente."),
                    Type("Barracas de campanha", "Movel", "Abrigo móvel em área pré-determinada, como campo ou descampado."),
                    Type("Módulo em área aberta", "Movel", "Tendas ou módulos em quadra sem cobertura fixa ou terreno plano fora de área de risco.")
                );
            }

            if (!await db.Municipalities.AnyAsync())
            {
                db.Municipalities.Add(new Municipality
                {
                    Id = Guid.NewGuid(),
                    Name = "Pinhais",
                    State = "PR"
                });
            }

            if (!await db.CatalogItems.AnyAsync())
            {
                db.CatalogItems.AddRange(
                    Item("7891000315005", "Água potável", "L", "Água"),
                    Item("7891000100011", "Arroz 5 kg", "un", "Alimento"),
                    Item("7891000100028", "Feijão 1 kg", "un", "Alimento"),
                    Item("7891000200008", "Kit higiene", "un", "Higiene"),
                    Item("7891000400001", "Colchonete", "un", "Dormitório"),
                    Item("7891000400002", "Cobertor", "un", "Dormitório")
                );
                await db.SaveChangesAsync();
            }

            if (!await db.ReliefKits.AnyAsync())
            {
                var hygiene = await db.CatalogItems.FirstAsync(i => i.Name == "Kit higiene");
                var food = await db.CatalogItems.FirstAsync(i => i.Name == "Arroz 5 kg");
                var beans = await db.CatalogItems.FirstAsync(i => i.Name == "Feijão 1 kg");
                var kit = new ReliefKit
                {
                    Id = Guid.NewGuid(),
                    Name = "Cesta familiar",
                    Purpose = "Entrega inicial no acolhimento"
                };
                db.ReliefKits.Add(kit);
                db.ReliefKitLines.AddRange(
                    new ReliefKitLine { Id = Guid.NewGuid(), KitId = kit.Id, CatalogItemId = food.Id, Quantity = 1 },
                    new ReliefKitLine { Id = Guid.NewGuid(), KitId = kit.Id, CatalogItemId = beans.Id, Quantity = 1 },
                    new ReliefKitLine { Id = Guid.NewGuid(), KitId = kit.Id, CatalogItemId = hygiene.Id, Quantity = 1 }
                );
            }

            await SeedMapAsync(db);
            await db.SaveChangesAsync();
        }

        private static async Task SeedMapAsync(RedeAbrigoDbContext db)
        {
            if (!await db.RiskAreas.AnyAsync())
            {
                db.RiskAreas.AddRange(
                    new RiskArea
                    {
                        Id = Guid.NewGuid(),
                        Name = "Baixada do Rio Iraí",
                        Kind = "Alagamento",
                        IsActive = true,
                        GeoJson = """{"type":"Polygon","coordinates":[[[-49.2055,-25.4380],[-49.1880,-25.4380],[-49.1865,-25.4525],[-49.2070,-25.4515],[-49.2055,-25.4380]]]}"""
                    },
                    new RiskArea
                    {
                        Id = Guid.NewGuid(),
                        Name = "Encosta Weissópolis",
                        Kind = "Deslizamento",
                        IsActive = true,
                        GeoJson = """{"type":"Polygon","coordinates":[[[-49.1780,-25.4305],[-49.1685,-25.4300],[-49.1670,-25.4395],[-49.1785,-25.4400],[-49.1780,-25.4305]]]}"""
                    }
                );
            }

            var coords = new Dictionary<string, (double Lat, double Lng)>(StringComparer.OrdinalIgnoreCase)
            {
                ["Escola Municipal Pinhais"] = (-25.4428, -49.1958),
                ["Ginásio Pinhais Centro"] = (-25.4456, -49.1902),
                ["Escola do Campo"] = (-22.9099, -47.0626),
                ["Ginásio Municipal"] = (-22.9056, -47.0608)
            };
            var shelters = await db.Shelters.Where(s => s.Latitude == null || s.Longitude == null).ToListAsync();
            foreach (var shelter in shelters)
            {
                if (coords.TryGetValue(shelter.Name, out var point))
                {
                    shelter.Latitude = point.Lat;
                    shelter.Longitude = point.Lng;
                }
                else if (string.Equals(shelter.City, "Pinhais", StringComparison.OrdinalIgnoreCase))
                {
                    shelter.Latitude = -25.4445;
                    shelter.Longitude = -49.1926;
                }
            }
        }

        private static async Task SeedAccessAsync(RedeAbrigoDbContext db)
        {
            AccessProfile adminProfile;
            if (!await db.AccessProfiles.AnyAsync())
            {
                adminProfile = Profile("Administrador", "Acesso total à base municipal e à gestão de usuários.", true, true, true, true, true, true, true);
                db.AccessProfiles.AddRange(
                    adminProfile,
                    Profile("Gestão municipal", "Cadastros de abrigo, apoiadores, mantimentos e estoque.", false, true, true, true, true, true, false),
                    Profile("Operação de campo", "Consulta e sincronização do tablet de campo.", false, false, false, false, false, false, true)
                );
                await db.SaveChangesAsync();
            }
            else
            {
                adminProfile = await db.AccessProfiles.FirstAsync(p => p.CanManageUsers);
            }

            if (!await db.Users.AnyAsync())
            {
                db.Users.Add(new AppUser
                {
                    Id = Guid.NewGuid(),
                    Name = "Administrador RedeAbrigo",
                    Login = "admin",
                    PasswordHash = PasswordService.Hash("admin123"),
                    Organ = "Defesa Civil",
                    AccessProfileId = adminProfile.Id,
                    IsActive = true,
                    CreatedAt = DateTime.Now
                });
                await db.SaveChangesAsync();
            }
        }

        private static AccessProfile Profile(string name, string description, bool users, bool municipality, bool shelters, bool supporters, bool supplies, bool stock, bool field) => new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = description,
            CanManageUsers = users,
            CanManageMunicipality = municipality,
            CanManageShelters = shelters,
            CanManageSupporters = supporters,
            CanManageSupplies = supplies,
            CanManageStock = stock,
            CanUseField = field,
            IsActive = true
        };

        private static ShelterType Type(string name, string installation, string description) => new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            Installation = installation,
            Description = description
        };

        private static CatalogItem Item(string barcode, string name, string unit, string category) => new()
        {
            Id = Guid.NewGuid(),
            Barcode = barcode,
            Name = name,
            Unit = unit,
            Category = category,
            DefaultScanQuantity = 1
        };
    }
}
