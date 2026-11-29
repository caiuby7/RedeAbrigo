using Microsoft.EntityFrameworkCore;

namespace RedeAbrigo.Data
{
    public static class SchemaPatch
    {
        public static async Task ApplyAsync(RedeAbrigoDbContext db)
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "Municipalities" (
                    "Id" TEXT NOT NULL CONSTRAINT "PK_Municipalities" PRIMARY KEY,
                    "Name" TEXT NOT NULL,
                    "State" TEXT NOT NULL,
                    "SquareMetersPerPerson" TEXT NOT NULL,
                    "PlanningDays" INTEGER NOT NULL,
                    "PeoplePerSink" INTEGER NOT NULL,
                    "PeoplePerToilet" INTEGER NOT NULL,
                    "PeoplePerShower" INTEGER NOT NULL,
                    "WaterLitersPerPersonPerDay" TEXT NOT NULL
                );
                """);

            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "ShelterLayouts" (
                    "ShelterId" TEXT NOT NULL CONSTRAINT "PK_ShelterLayouts" PRIMARY KEY,
                    "RoomReception" INTEGER NOT NULL,
                    "RoomDormitory" INTEGER NOT NULL,
                    "RoomDining" INTEGER NOT NULL,
                    "RoomHealth" INTEGER NOT NULL,
                    "RoomStorage" INTEGER NOT NULL,
                    "RoomRecreation" INTEGER NOT NULL,
                    "Showers" INTEGER NOT NULL,
                    "Sinks" INTEGER NOT NULL,
                    "Infants" INTEGER NOT NULL,
                    "IsAccessible" INTEGER NOT NULL,
                    "HasVentilation" INTEGER NOT NULL,
                    "HasPotableWater" INTEGER NOT NULL,
                    "HasPower" INTEGER NOT NULL,
                    "KeepsFamiliesTogether" INTEGER NOT NULL,
                    "HasReducedMobility" INTEGER NOT NULL,
                    "HasHealthIsolation" INTEGER NOT NULL,
                    "HasSecurityLighting" INTEGER NOT NULL,
                    CONSTRAINT "FK_ShelterLayouts_Shelters_ShelterId" FOREIGN KEY ("ShelterId") REFERENCES "Shelters" ("Id") ON DELETE CASCADE
                );
                """);

            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "AccessProfiles" (
                    "Id" TEXT NOT NULL CONSTRAINT "PK_AccessProfiles" PRIMARY KEY,
                    "Name" TEXT NOT NULL,
                    "Description" TEXT NOT NULL,
                    "CanManageUsers" INTEGER NOT NULL,
                    "CanManageMunicipality" INTEGER NOT NULL,
                    "CanManageShelters" INTEGER NOT NULL,
                    "CanManageSupporters" INTEGER NOT NULL,
                    "CanManageSupplies" INTEGER NOT NULL,
                    "CanManageStock" INTEGER NOT NULL,
                    "CanUseField" INTEGER NOT NULL,
                    "IsActive" INTEGER NOT NULL
                );
                """);

            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "Users" (
                    "Id" TEXT NOT NULL CONSTRAINT "PK_Users" PRIMARY KEY,
                    "Name" TEXT NOT NULL,
                    "Login" TEXT NOT NULL,
                    "PasswordHash" TEXT NOT NULL,
                    "Organ" TEXT NOT NULL,
                    "AccessProfileId" TEXT NOT NULL,
                    "IsActive" INTEGER NOT NULL,
                    "CreatedAt" TEXT NOT NULL,
                    CONSTRAINT "FK_Users_AccessProfiles_AccessProfileId" FOREIGN KEY ("AccessProfileId") REFERENCES "AccessProfiles" ("Id") ON DELETE RESTRICT
                );
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_Users_Login" ON "Users" ("Login");
                """);

            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "AuthSessions" (
                    "Id" TEXT NOT NULL CONSTRAINT "PK_AuthSessions" PRIMARY KEY,
                    "UserId" TEXT NOT NULL,
                    "Token" TEXT NOT NULL,
                    "CreatedAt" TEXT NOT NULL,
                    "ExpiresAt" TEXT NOT NULL,
                    CONSTRAINT "FK_AuthSessions_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_AuthSessions_Token" ON "AuthSessions" ("Token");
                """);

            await EnsureColumnAsync(db, "Shelters", "Latitude", "REAL NULL");
            await EnsureColumnAsync(db, "Shelters", "Longitude", "REAL NULL");
            await EnsureColumnAsync(db, "Shelters", "FloorPlanPath", "TEXT NULL");

            await EnsureColumnAsync(db, "ShelterProfiles", "CoeContact", "TEXT NULL");
            await EnsureColumnAsync(db, "ShelterProfiles", "IntermunicipalNote", "TEXT NULL");
            await EnsureColumnAsync(db, "ShelterProfiles", "EventStartedAt", "TEXT NULL");
            await EnsureColumnAsync(db, "ShelterProfiles", "PlannedDeactivationAt", "TEXT NULL");
            await EnsureColumnAsync(db, "ShelterProfiles", "FirstAdmissionAt", "TEXT NULL");
            await EnsureColumnAsync(db, "ShelterProfiles", "DeactivatedAt", "TEXT NULL");
            await EnsureColumnAsync(db, "ShelterProfiles", "ActivationTargetHours", "INTEGER NOT NULL DEFAULT 48");

            await EnsureColumnAsync(db, "Households", "HousingDestination", "TEXT NOT NULL DEFAULT 'AindaAguardando'");
            await EnsureColumnAsync(db, "LessonsLearned", "Kind", "TEXT NOT NULL DEFAULT 'Licao'");

            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "RiskAreas" (
                    "Id" TEXT NOT NULL CONSTRAINT "PK_RiskAreas" PRIMARY KEY,
                    "Name" TEXT NOT NULL,
                    "Kind" TEXT NOT NULL,
                    "GeoJson" TEXT NOT NULL,
                    "IsActive" INTEGER NOT NULL
                );
                """);

            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "ShelterInspections" (
                    "ShelterId" TEXT NOT NULL CONSTRAINT "PK_ShelterInspections" PRIMARY KEY,
                    "ContingencyPlanRef" TEXT NOT NULL,
                    "ActorsJson" TEXT NOT NULL,
                    "ChecklistJson" TEXT NOT NULL,
                    "Aptitude" INTEGER NOT NULL,
                    "Summary" TEXT NOT NULL,
                    "InspectedAt" TEXT NULL,
                    "UpdatedAt" TEXT NOT NULL,
                    "ReceptionAreaM2" TEXT NOT NULL,
                    "HasTriageSocialWorker" INTEGER NOT NULL,
                    "HasTriageHealth" INTEGER NOT NULL,
                    "HasTriageCivilDefense" INTEGER NOT NULL,
                    "BathroomsTotal" INTEGER NOT NULL,
                    "BathroomsFemale" INTEGER NOT NULL,
                    "BathroomsMale" INTEGER NOT NULL,
                    "BathroomsAccessible" INTEGER NOT NULL,
                    "KitchenExists" INTEGER NOT NULL,
                    "DiningAreaM2" TEXT NOT NULL,
                    "GasType" TEXT NOT NULL,
                    "GasOutsideKitchen" INTEGER NOT NULL,
                    "KitchenSinks" INTEGER NOT NULL,
                    "StoveBurners" INTEGER NOT NULL,
                    "RoomsCount" INTEGER NOT NULL,
                    "RoomsAreaM2" TEXT NOT NULL,
                    "RoomsCanAdaptDormitory" INTEGER NOT NULL,
                    "VehicleAccessLight" INTEGER NOT NULL,
                    "VehicleAccessHeavy" INTEGER NOT NULL,
                    "HasFence" INTEGER NOT NULL,
                    "HasSpda" INTEGER NOT NULL,
                    "WaterTankLiters" TEXT NOT NULL,
                    CONSTRAINT "FK_ShelterInspections_Shelters_ShelterId" FOREIGN KEY ("ShelterId") REFERENCES "Shelters" ("Id") ON DELETE CASCADE
                );
                """);
        }

        private static async Task EnsureColumnAsync(RedeAbrigoDbContext db, string table, string column, string definition)
        {
            var connection = db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
                await connection.OpenAsync();
            var exists = false;
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = $"PRAGMA table_info(\"{table}\")";
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
            }
            if (!exists)
                await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {definition}");
        }
    }
}
