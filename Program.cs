using Microsoft.EntityFrameworkCore;
using RedeAbrigo.Data;
using RedeAbrigo.Endpoints;
using RedeAbrigo.Models;
using RedeAbrigo.Services;

var builder = WebApplication.CreateBuilder(args);
var dbPath = Path.Combine(builder.Environment.ContentRootPath, "abrigo.db");
builder.Services.AddDbContext<RedeAbrigoDbContext>(options => options.UseSqlite($"Data Source={dbPath}"));
builder.Services.AddScoped<FieldOperationsService>();
builder.Services.AddScoped<ShelterLifecycleService>();
builder.Services.AddScoped<ShelterInspectionService>();

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RedeAbrigoDbContext>();
    await db.Database.EnsureCreatedAsync();
    await SchemaPatch.ApplyAsync(db);
    await ReferenceData.SeedAsync(db);
}

var staticProvider = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
staticProvider.Mappings[".webmanifest"] = "application/manifest+json";
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = staticProvider });

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api")
        && !context.Request.Path.StartsWithSegments("/api/auth/login"))
    {
        using var scope = context.RequestServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RedeAbrigoDbContext>();
        var token = ReadToken(context.Request);
        if (string.IsNullOrWhiteSpace(token))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync("Faça login para continuar.");
            return;
        }
        var session = await db.AuthSessions.Include(s => s.User!).ThenInclude(u => u.AccessProfile)
            .FirstOrDefaultAsync(s => s.Token == token);
        if (session?.User?.AccessProfile == null || session.ExpiresAt < DateTime.Now || !session.User.IsActive)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync("Sessão inválida ou expirada.");
            return;
        }
        context.Items["User"] = session.User;
        context.Items["UserName"] = session.User.Name;
        context.Items["Profile"] = session.User.AccessProfile;
        var profile = session.User.AccessProfile;
        var path = context.Request.Path.Value ?? "";
        var method = context.Request.Method;
        if (path.StartsWith("/api/usuarios") || path.StartsWith("/api/perfis"))
        {
            if (!profile.CanManageUsers) { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync("Sem permissão de administrador."); return; }
        }
        else if (path.StartsWith("/api/municipio") && method != "GET" && !profile.CanManageMunicipality)
        { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync("Sem permissão para o município."); return; }
        else if ((path.Contains("/ativar") || path.Contains("/desativar") || path.Contains("/relatorio") || path.Contains("/licoes") || path.Contains("/transicao") || path.Contains("/vistoria")) && !profile.CanManageShelters && !profile.CanUseField)
        { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync("Sem permissão para o ciclo do abrigo."); return; }
        else if ((path.Contains("/familias") || path.Contains("/ocorrencias") || path.Contains("/encaminhamentos") || path.Contains("/equipe") || path.Contains("/busca") || path.Contains("/kits"))
                 && method != "GET" && !profile.CanUseField && !profile.CanManageShelters)
        { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync("Sem permissão de operação de campo."); return; }
        else if (path.StartsWith("/api/apoiadores") && method != "GET" && !profile.CanManageSupporters)
        { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync("Sem permissão de apoiadores."); return; }
        else if (path.StartsWith("/api/mantimentos") && method != "GET" && !profile.CanManageSupplies)
        { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync("Sem permissão de mantimentos."); return; }
        else if (path.StartsWith("/api/estoque") && method != "GET" && !profile.CanManageStock)
        { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync("Sem permissão de estoque."); return; }
        else if (path.StartsWith("/api/abrigos") && method != "GET" && !path.Contains("/familias") && !path.Contains("/kits") && !path.Contains("/equipe") && !path.Contains("/ocorrencias") && !path.Contains("/encaminhamentos") && !path.Contains("/busca") && !path.Contains("/ativar") && !path.Contains("/desativar") && !path.Contains("/vistoria") && !path.Contains("/relatorio") && !path.Contains("/licoes") && !path.Contains("/transicao") && !profile.CanManageShelters)
        { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync("Sem permissão de abrigos."); return; }
    }
    await next();
});

var api = app.MapGroup("/api");
app.MapOperations();

api.MapPost("/auth/login", async (LoginRequest input, RedeAbrigoDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(input.Login) || string.IsNullOrWhiteSpace(input.Password))
        return Results.BadRequest("Informe o usuário e a senha.");
    var user = await db.Users.Include(u => u.AccessProfile)
        .FirstOrDefaultAsync(u => u.Login == input.Login.Trim());
    if (user == null || !user.IsActive || user.AccessProfile == null || !user.AccessProfile.IsActive)
        return Results.Unauthorized();
    if (!PasswordService.Verify(input.Password, user.PasswordHash))
        return Results.Unauthorized();
    var session = new AuthSession
    {
        Id = Guid.NewGuid(),
        UserId = user.Id,
        Token = Convert.ToBase64String(Guid.NewGuid().ToByteArray()) + Convert.ToBase64String(Guid.NewGuid().ToByteArray()),
        CreatedAt = DateTime.Now,
        ExpiresAt = DateTime.Now.AddDays(7)
    };
    db.AuthSessions.Add(session);
    await db.SaveChangesAsync();
    return Results.Ok(AuthPayload(user, user.AccessProfile, session.Token));
});

api.MapPost("/auth/logout", async (HttpRequest request, RedeAbrigoDbContext db) =>
{
    var token = ReadToken(request);
    if (!string.IsNullOrWhiteSpace(token))
    {
        var sessions = await db.AuthSessions.Where(s => s.Token == token).ToListAsync();
        db.AuthSessions.RemoveRange(sessions);
        await db.SaveChangesAsync();
    }
    return Results.Ok(new { ok = true });
});

api.MapGet("/auth/me", async (HttpRequest request, RedeAbrigoDbContext db) =>
{
    var session = await CurrentSession(request, db);
    if (session?.User?.AccessProfile == null) return Results.Unauthorized();
    return Results.Ok(AuthPayload(session.User, session.User.AccessProfile, session.Token));
});

api.MapGet("/perfis", async (HttpRequest request, RedeAbrigoDbContext db) =>
{
    var auth = await RequirePermission(request, db, p => p.CanManageUsers);
    if (auth.Error != null) return auth.Error;
    var profiles = await db.AccessProfiles.OrderBy(p => p.Name).ToListAsync();
    return Results.Ok(profiles.Select(ToProfileResponse));
});

api.MapPost("/perfis", async (ProfileWrite input, HttpRequest request, RedeAbrigoDbContext db) =>
{
    var auth = await RequirePermission(request, db, p => p.CanManageUsers);
    if (auth.Error != null) return auth.Error;
    if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest("Informe o nome do perfil.");
    var profile = ApplyProfile(new AccessProfile { Id = Guid.NewGuid(), IsActive = true }, input);
    db.AccessProfiles.Add(profile);
    db.SyncQueues.Add(Queue("AccessProfile", profile.Id, "perfil:" + profile.Id, profile.Name));
    await db.SaveChangesAsync();
    return Results.Created($"/api/perfis/{profile.Id}", ToProfileResponse(profile));
});

api.MapPut("/perfis/{id:guid}", async (Guid id, ProfileWrite input, HttpRequest request, RedeAbrigoDbContext db) =>
{
    var auth = await RequirePermission(request, db, p => p.CanManageUsers);
    if (auth.Error != null) return auth.Error;
    var profile = await db.AccessProfiles.FindAsync(id);
    if (profile == null) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest("Informe o nome do perfil.");
    ApplyProfile(profile, input);
    db.SyncQueues.Add(Queue("AccessProfile", profile.Id, "perfil:" + profile.Id + ":atualizar:" + DateTime.Now.Ticks, profile.Name));
    await db.SaveChangesAsync();
    return Results.Ok(ToProfileResponse(profile));
});

api.MapGet("/usuarios", async (HttpRequest request, RedeAbrigoDbContext db) =>
{
    var auth = await RequirePermission(request, db, p => p.CanManageUsers);
    if (auth.Error != null) return auth.Error;
    var users = await db.Users.Include(u => u.AccessProfile).OrderBy(u => u.Name).ToListAsync();
    return Results.Ok(users.Select(u => ToUserResponse(u, u.AccessProfile)));
});

api.MapPost("/usuarios", async (UserWrite input, HttpRequest request, RedeAbrigoDbContext db) =>
{
    var auth = await RequirePermission(request, db, p => p.CanManageUsers);
    if (auth.Error != null) return auth.Error;
    var error = await ValidateUser(input, db, null);
    if (error != null) return Results.BadRequest(error);
    var user = new AppUser
    {
        Id = Guid.NewGuid(),
        Name = input.Name.Trim(),
        Login = input.Login.Trim(),
        PasswordHash = PasswordService.Hash(input.Password!),
        Organ = string.IsNullOrWhiteSpace(input.Organ) ? "Defesa Civil" : input.Organ.Trim(),
        AccessProfileId = input.AccessProfileId,
        IsActive = input.IsActive,
        CreatedAt = DateTime.Now
    };
    db.Users.Add(user);
    db.SyncQueues.Add(Queue("AppUser", user.Id, "usuario:" + user.Id, user.Login));
    await db.SaveChangesAsync();
    await db.Entry(user).Reference(u => u.AccessProfile).LoadAsync();
    return Results.Created($"/api/usuarios/{user.Id}", ToUserResponse(user, user.AccessProfile));
});

api.MapPut("/usuarios/{id:guid}", async (Guid id, UserWrite input, HttpRequest request, RedeAbrigoDbContext db) =>
{
    var auth = await RequirePermission(request, db, p => p.CanManageUsers);
    if (auth.Error != null) return auth.Error;
    var user = await db.Users.Include(u => u.AccessProfile).FirstOrDefaultAsync(u => u.Id == id);
    if (user == null) return Results.NotFound();
    var error = await ValidateUser(input, db, id);
    if (error != null) return Results.BadRequest(error);
    user.Name = input.Name.Trim();
    user.Login = input.Login.Trim();
    user.Organ = string.IsNullOrWhiteSpace(input.Organ) ? user.Organ : input.Organ.Trim();
    user.AccessProfileId = input.AccessProfileId;
    user.IsActive = input.IsActive;
    if (!string.IsNullOrWhiteSpace(input.Password))
        user.PasswordHash = PasswordService.Hash(input.Password);
    db.SyncQueues.Add(Queue("AppUser", user.Id, "usuario:" + user.Id + ":atualizar:" + DateTime.Now.Ticks, user.Login));
    await db.SaveChangesAsync();
    await db.Entry(user).Reference(u => u.AccessProfile).LoadAsync();
    return Results.Ok(ToUserResponse(user, user.AccessProfile));
});

api.MapGet("/painel", async (RedeAbrigoDbContext db) =>
{
    var shelters = await db.Shelters.Include(s => s.ShelterType).ToListAsync();
    var profiles = await db.ShelterProfiles.ToDictionaryAsync(p => p.ShelterId);
    var layouts = await db.ShelterLayouts.ToDictionaryAsync(l => l.ShelterId);
    var city = await db.Municipalities.OrderBy(m => m.Name).FirstOrDefaultAsync();
    var supplies = await db.CatalogItems.CountAsync();
    var supporters = await db.Supporters.CountAsync();
    var pending = await db.SyncQueues.CountAsync(item => item.Status == SyncStatus.Pending);
    var households = await db.Households.Where(h => h.LeftAt == null).ToListAsync();
    var waitingHousing = households.Count(h => h.HousingDestination == "AindaAguardando");
    var activeShelters = shelters.Where(s => s.Phase == ShelterPhase.Ativo).ToList();
    double? avgActivationHours = null;
    var activationSamples = activeShelters
        .Select(s => profiles.GetValueOrDefault(s.Id))
        .Where(p => p?.EventStartedAt != null && p.ActivatedAt != default)
        .Select(p => (p!.ActivatedAt - p.EventStartedAt!.Value).TotalHours)
        .ToList();
    if (activationSamples.Count > 0) avgActivationHours = Math.Round(activationSamples.Average(), 1);
    var serviceScores = activeShelters.Select(s =>
    {
        profiles.TryGetValue(s.Id, out var profile);
        layouts.TryGetValue(s.Id, out var layout);
        var flags = new[]
        {
            layout?.HasPotableWater == true || profile?.HasPotableWater == true,
            layout?.HasPower == true || profile?.HasPower == true,
            s.Toilets > 0 || profile?.HasSanitation == true,
            profile?.HasFoodService == true,
            layout?.HasHealthIsolation == true || profile?.HasHealthService == true,
            profile?.HasPsychosocialSupport == true,
            layout?.HasSecurityLighting == true || profile?.HasSecurity == true,
            profile?.HasCommunityBoard == true
        };
        return flags.Count(x => x) * 100.0 / flags.Length;
    }).ToList();
    return Results.Ok(new
    {
        municipio = city == null ? null : new { city.Name, city.State, city.SquareMetersPerPerson, city.PlanningDays, city.PeoplePerSink, city.PeoplePerToilet, city.PeoplePerShower },
        abrigos = shelters.Count,
        preCadastros = shelters.Count(s => s.Phase == ShelterPhase.PreCadastro),
        planejados = shelters.Count(s => s.Phase == ShelterPhase.Planejado),
        ativos = shelters.Count(s => s.Phase == ShelterPhase.Ativo),
        desativados = shelters.Count(s => s.Phase == ShelterPhase.Desativado),
        ocupacao = shelters.Sum(s => s.CurrentOccupancy),
        capacidade = shelters.Sum(s => s.MaxCapacity),
        mantimentos = supplies,
        apoiadores = supporters,
        fila = pending,
        familiasAguardandoMoradia = waitingHousing,
        tempoMedioAtivacaoHoras = avgActivationHours,
        percentualServicosAtivos = serviceScores.Count == 0 ? 0 : Math.Round(serviceScores.Average(), 1)
    });
});

api.MapGet("/tipos-abrigo", async (RedeAbrigoDbContext db) =>
    await db.ShelterTypes.OrderBy(t => t.Installation).ThenBy(t => t.Name).ToListAsync());

api.MapPost("/tipos-abrigo", async (ShelterType input, RedeAbrigoDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest("Informe o nome do tipo.");
    input.Id = Guid.NewGuid();
    input.Installation = input.Installation == "Movel" ? "Movel" : "Fixa";
    db.ShelterTypes.Add(input);
    await db.SaveChangesAsync();
    return Results.Created($"/api/tipos-abrigo/{input.Id}", input);
});

api.MapGet("/municipio", async (RedeAbrigoDbContext db) =>
    await db.Municipalities.OrderBy(m => m.Name).FirstAsync());

api.MapPut("/municipio", async (Municipality input, RedeAbrigoDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest("Informe o município.");
    if (input.SquareMetersPerPerson <= 0 || input.PlanningDays <= 0 || input.PeoplePerSink <= 0 || input.PeoplePerToilet <= 0 || input.PeoplePerShower <= 0 || input.WaterLitersPerPersonPerDay <= 0)
        return Results.BadRequest("As referências do município precisam ser maiores que zero.");
    var current = await db.Municipalities.FirstAsync();
    current.Name = input.Name.Trim();
    current.State = string.IsNullOrWhiteSpace(input.State) ? current.State : input.State.Trim();
    current.SquareMetersPerPerson = input.SquareMetersPerPerson;
    current.PlanningDays = input.PlanningDays;
    current.PeoplePerSink = input.PeoplePerSink;
    current.PeoplePerToilet = input.PeoplePerToilet;
    current.PeoplePerShower = input.PeoplePerShower;
    current.WaterLitersPerPersonPerDay = input.WaterLitersPerPersonPerDay;
    db.SyncQueues.Add(Queue("Municipality", current.Id, "municipio:" + current.Id + ":" + DateTime.Now.Ticks, current.Name));
    await db.SaveChangesAsync();
    return Results.Ok(current);
});

api.MapPost("/abrigos/dimensionar", async (DimensionRequest input, RedeAbrigoDbContext db) =>
{
    var standards = await StandardsOf(db);
    var stock = await StockOnHand(db, input.ShelterId);
    try
    {
        var dimension = ShelterPlanningService.Dimension(ToDimensionInput(input, standards, stock));
        return Results.Ok(dimension);
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(error.Message);
    }
});

api.MapGet("/abrigos", async (RedeAbrigoDbContext db) =>
{
    var standards = await StandardsOf(db);
    var shelters = await db.Shelters.Include(s => s.ShelterType).OrderBy(s => s.Name).ToListAsync();
    var links = await db.ShelterSupporters.ToListAsync();
    var layouts = await db.ShelterLayouts.ToDictionaryAsync(l => l.ShelterId);
    var profiles = await db.ShelterProfiles.ToDictionaryAsync(p => p.ShelterId);
    var inspections = await db.ShelterInspections.ToDictionaryAsync(i => i.ShelterId);
    return shelters.Select(s => ToShelterResponse(
        s,
        links.Where(l => l.ShelterId == s.Id).Select(l => l.SupporterId).ToArray(),
        layouts.GetValueOrDefault(s.Id),
        standards,
        profiles.GetValueOrDefault(s.Id),
        inspections.GetValueOrDefault(s.Id)));
});

api.MapGet("/mapa", async (RedeAbrigoDbContext db) =>
{
    var city = await db.Municipalities.FirstOrDefaultAsync();
    var standards = await StandardsOf(db);
    var shelters = await db.Shelters.Include(s => s.ShelterType).OrderBy(s => s.Name).ToListAsync();
    var layouts = await db.ShelterLayouts.ToDictionaryAsync(l => l.ShelterId);
    var risks = await db.RiskAreas.Where(r => r.IsActive).OrderBy(r => r.Name).ToListAsync();
    var centerLat = -25.4445;
    var centerLng = -49.1926;
    var withCoords = shelters.Where(s => s.Latitude != null && s.Longitude != null).ToList();
    if (withCoords.Count > 0)
    {
        centerLat = withCoords.Average(s => s.Latitude!.Value);
        centerLng = withCoords.Average(s => s.Longitude!.Value);
    }
    return new
    {
        city = city?.Name ?? "Pinhais",
        state = city?.State ?? "PR",
        center = new { lat = centerLat, lng = centerLng },
        zoom = 13,
        shelters = shelters.Select(s =>
        {
            layouts.TryGetValue(s.Id, out var layout);
            return new
            {
                s.Id,
                s.Name,
                phase = s.Phase.ToString(),
                s.Address,
                s.City,
                s.District,
                s.IsRiskArea,
                s.CurrentOccupancy,
                s.MaxCapacity,
                s.Latitude,
                s.Longitude,
                floorPlanPath = s.FloorPlanPath,
                typeName = s.ShelterType?.Name,
                layout = layout == null ? null : new
                {
                    layout.RoomReception,
                    layout.RoomDormitory,
                    layout.RoomDining,
                    layout.RoomHealth,
                    layout.RoomStorage,
                    layout.RoomRecreation
                },
                estimatedCapacity = s.AreaM2 <= 0 ? 0 : (int)Math.Floor(s.AreaM2 / standards.SquareMetersPerPerson)
            };
        }),
        riskAreas = risks.Select(r => new { r.Id, r.Name, r.Kind, geoJson = r.GeoJson })
    };
});

api.MapPost("/abrigos/{id:guid}/croqui", async (Guid id, HttpRequest request, RedeAbrigoDbContext db, IWebHostEnvironment env) =>
{
    var shelter = await db.Shelters.FindAsync(id);
    if (shelter == null) return Results.NotFound();
    if (!request.HasFormContentType) return Results.BadRequest("Envie a imagem do croqui.");
    var file = request.Form.Files.FirstOrDefault();
    if (file == null || file.Length == 0) return Results.BadRequest("Selecione um arquivo de croqui ou planta.");
    var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
    if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".pdf"))
        return Results.BadRequest("Use PNG, JPG, WEBP, GIF ou PDF.");
    if (file.Length > 8 * 1024 * 1024) return Results.BadRequest("Arquivo maior que 8 MB.");
    var folder = Path.Combine(env.ContentRootPath, "wwwroot", "uploads", "croquis");
    Directory.CreateDirectory(folder);
    var fileName = $"{id:N}{ext}";
    var path = Path.Combine(folder, fileName);
    await using (var stream = File.Create(path))
        await file.CopyToAsync(stream);
    shelter.FloorPlanPath = $"/uploads/croquis/{fileName}";
    await db.SaveChangesAsync();
    return Results.Ok(new { floorPlanPath = shelter.FloorPlanPath });
});

api.MapPost("/abrigos", async (ShelterWrite input, RedeAbrigoDbContext db) =>
{
    var standards = await StandardsOf(db);
    var error = await ValidateShelter(input, db, standards);
    if (error != null) return Results.BadRequest(error);
    var shelter = new Shelter { Id = Guid.NewGuid(), CreatedAt = DateTime.Now };
    ApplyShelter(shelter, input, standards);
    db.Shelters.Add(shelter);
    await ReplaceSupporters(db, shelter.Id, input.SupporterIds);
    UpsertLayout(db, shelter.Id, input.Layout);
    UpsertProfile(db, shelter, input, standards);
    db.SyncQueues.Add(Queue("Shelter", shelter.Id, "abrigo:" + shelter.Id, shelter.Name));
    await db.SaveChangesAsync();
    await db.Entry(shelter).Reference(s => s.ShelterType).LoadAsync();
    return Results.Created($"/api/abrigos/{shelter.Id}", ToShelterResponse(shelter, input.SupporterIds ?? Array.Empty<Guid>(), input.Layout == null ? null : await db.ShelterLayouts.FindAsync(shelter.Id), standards, await db.ShelterProfiles.FindAsync(shelter.Id), await db.ShelterInspections.FindAsync(shelter.Id)));
});

api.MapPut("/abrigos/{id:guid}", async (Guid id, ShelterWrite input, RedeAbrigoDbContext db) =>
{
    var standards = await StandardsOf(db);
    var shelter = await db.Shelters.Include(s => s.ShelterType).FirstOrDefaultAsync(s => s.Id == id);
    if (shelter == null) return Results.NotFound();
    var error = await ValidateShelter(input, db, standards);
    if (error != null) return Results.BadRequest(error);
    ApplyShelter(shelter, input, standards);
    await ReplaceSupporters(db, id, input.SupporterIds);
    UpsertLayout(db, id, input.Layout);
    UpsertProfile(db, shelter, input, standards);
    shelter.IsSynced = true;
    db.SyncQueues.Add(Queue("Shelter", shelter.Id, "abrigo:" + shelter.Id + ":atualizar:" + DateTime.Now.Ticks, shelter.Name));
    await db.SaveChangesAsync();
    return Results.Ok(ToShelterResponse(shelter, input.SupporterIds ?? Array.Empty<Guid>(), await db.ShelterLayouts.FindAsync(id), standards, await db.ShelterProfiles.FindAsync(id), await db.ShelterInspections.FindAsync(id)));
});

api.MapGet("/apoiadores", async (RedeAbrigoDbContext db) =>
    await db.Supporters.OrderBy(s => s.Name).ToListAsync());

api.MapPost("/apoiadores", async (Supporter input, RedeAbrigoDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.Kind))
        return Results.BadRequest("Informe o nome e o tipo de apoiador.");
    input.Id = Guid.NewGuid();
    db.Supporters.Add(input);
    db.SyncQueues.Add(Queue("Supporter", input.Id, "apoiador:" + input.Id, input.Name));
    await db.SaveChangesAsync();
    return Results.Created($"/api/apoiadores/{input.Id}", input);
});

api.MapPut("/apoiadores/{id:guid}", async (Guid id, Supporter input, RedeAbrigoDbContext db) =>
{
    var current = await db.Supporters.FindAsync(id);
    if (current == null) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.Kind))
        return Results.BadRequest("Informe o nome e o tipo de apoiador.");
    current.Name = input.Name.Trim();
    current.Kind = input.Kind.Trim();
    current.ContactName = input.ContactName?.Trim() ?? "";
    current.Phone = input.Phone?.Trim() ?? "";
    current.SupportOffered = input.SupportOffered?.Trim() ?? "";
    await db.SaveChangesAsync();
    return Results.Ok(current);
});

api.MapGet("/mantimentos", async (RedeAbrigoDbContext db) =>
    await db.CatalogItems.OrderBy(i => i.Category).ThenBy(i => i.Name).ToListAsync());

api.MapPost("/mantimentos", async (CatalogItem input, RedeAbrigoDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.Barcode))
        return Results.BadRequest("Informe o nome e o código do mantimento.");
    if (await db.CatalogItems.AnyAsync(i => i.Barcode == input.Barcode))
        return Results.BadRequest("Esse código já está no cadastro.");
    input.Id = Guid.NewGuid();
    input.Unit = string.IsNullOrWhiteSpace(input.Unit) ? "un" : input.Unit.Trim();
    input.Category = string.IsNullOrWhiteSpace(input.Category) ? "Geral" : input.Category.Trim();
    db.CatalogItems.Add(input);
    await db.SaveChangesAsync();
    return Results.Created($"/api/mantimentos/{input.Id}", input);
});

api.MapPut("/mantimentos/{id:guid}", async (Guid id, CatalogItem input, RedeAbrigoDbContext db) =>
{
    var current = await db.CatalogItems.FindAsync(id);
    if (current == null) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.Barcode))
        return Results.BadRequest("Informe o nome e o código do mantimento.");
    if (await db.CatalogItems.AnyAsync(i => i.Barcode == input.Barcode && i.Id != id))
        return Results.BadRequest("Esse código já está no cadastro.");
    current.Name = input.Name.Trim();
    current.Barcode = input.Barcode.Trim();
    current.Unit = string.IsNullOrWhiteSpace(input.Unit) ? "un" : input.Unit.Trim();
    current.Category = string.IsNullOrWhiteSpace(input.Category) ? "Geral" : input.Category.Trim();
    await db.SaveChangesAsync();
    return Results.Ok(current);
});

api.MapGet("/estoque", async (Guid shelterId, RedeAbrigoDbContext db) =>
{
    var rows = await db.StockBalances.Include(b => b.CatalogItem)
        .Where(b => b.ShelterId == shelterId).ToListAsync();
    return rows.Select(b => new
    {
        b.Id,
        b.CatalogItemId,
        b.CatalogItem.Name,
        b.CatalogItem.Unit,
        b.CatalogItem.Barcode,
        b.CatalogItem.Category,
        b.Quantity,
        b.MinimumThreshold
    });
});

api.MapPost("/estoque", async (StockWrite input, RedeAbrigoDbContext db) =>
{
    if (input.Quantity <= 0) return Results.BadRequest("Informe uma quantidade maior que zero.");
    var shelter = await db.Shelters.FindAsync(input.ShelterId);
    var item = await db.CatalogItems.FindAsync(input.CatalogItemId);
    if (shelter == null || item == null) return Results.BadRequest("Abrigo ou mantimento não encontrado.");
    var balance = await db.StockBalances.FirstOrDefaultAsync(b => b.ShelterId == input.ShelterId && b.CatalogItemId == input.CatalogItemId);
    if (balance == null)
    {
        balance = new StockBalance
        {
            Id = Guid.NewGuid(),
            ShelterId = input.ShelterId,
            CatalogItemId = input.CatalogItemId,
            MinimumThreshold = input.MinimumThreshold
        };
        db.StockBalances.Add(balance);
    }
    if (!input.Inbound && balance.Quantity < input.Quantity)
        return Results.BadRequest($"Saída recusada: o saldo é {balance.Quantity} e a saída pedida é {input.Quantity}.");
    balance.Quantity += input.Inbound ? input.Quantity : -input.Quantity;
    if (input.MinimumThreshold > 0) balance.MinimumThreshold = input.MinimumThreshold;
    db.StockMovements.Add(new StockMovement
    {
        Id = Guid.NewGuid(),
        ShelterId = input.ShelterId,
        CatalogItemId = input.CatalogItemId,
        Quantity = input.Quantity,
        IsInbound = input.Inbound,
        Reason = string.IsNullOrWhiteSpace(input.Reason) ? (input.Inbound ? "Entrada" : "Saída") : input.Reason.Trim(),
        PerformedBy = "gestão",
        CreatedAt = DateTime.Now
    });
    db.SyncQueues.Add(Queue("StockBalance", balance.Id, "estoque:" + balance.Id + ":" + DateTime.Now.Ticks, item.Name));
    await db.SaveChangesAsync();
    return Results.Ok(new { balance.Quantity, item.Name, item.Unit });
});

api.MapPost("/sync", async (SyncBatch batch, RedeAbrigoDbContext db) =>
{
    var applied = new List<string>();
    var duplicated = new List<string>();
    foreach (var operation in batch.Operations ?? new List<SyncOperation>())
    {
        if (string.IsNullOrWhiteSpace(operation.IdempotencyKey)) continue;
        if (await db.SyncQueues.AnyAsync(item => item.IdempotencyKey == operation.IdempotencyKey))
        {
            duplicated.Add(operation.IdempotencyKey);
            continue;
        }

        if (operation.Entity == "Shelter" && operation.Shelter != null)
        {
            var standards = await StandardsOf(db);
            var error = await ValidateShelter(operation.Shelter, db, standards);
            if (error != null) return Results.BadRequest(error);
            var shelterId = operation.EntityId == Guid.Empty ? Guid.NewGuid() : operation.EntityId;
            var shelter = await db.Shelters.FindAsync(shelterId);
            if (shelter == null)
            {
                shelter = new Shelter { Id = shelterId, CreatedAt = DateTime.Now, IsSynced = true };
                db.Shelters.Add(shelter);
            }
            ApplyShelter(shelter, operation.Shelter, standards);
            await ReplaceSupporters(db, shelter.Id, operation.Shelter.SupporterIds);
            UpsertLayout(db, shelter.Id, operation.Shelter.Layout);
            UpsertProfile(db, shelter, operation.Shelter, standards);
        }
        else if (operation.Entity == "Municipality" && operation.Municipality != null)
        {
            var current = await db.Municipalities.FirstOrDefaultAsync();
            if (current != null)
            {
                current.Name = operation.Municipality.Name;
                current.State = operation.Municipality.State;
                current.SquareMetersPerPerson = operation.Municipality.SquareMetersPerPerson;
                current.PlanningDays = operation.Municipality.PlanningDays;
                current.PeoplePerSink = operation.Municipality.PeoplePerSink;
                current.PeoplePerToilet = operation.Municipality.PeoplePerToilet;
                current.PeoplePerShower = operation.Municipality.PeoplePerShower;
                current.WaterLitersPerPersonPerDay = operation.Municipality.WaterLitersPerPersonPerDay;
            }
        }
        else if (operation.Entity == "Supporter" && operation.Supporter != null)
        {
            operation.Supporter.Id = operation.EntityId == Guid.Empty ? Guid.NewGuid() : operation.EntityId;
            db.Supporters.Add(operation.Supporter);
        }
        else if (operation.Entity == "CatalogItem" && operation.Supply != null)
        {
            if (!await db.CatalogItems.AnyAsync(i => i.Barcode == operation.Supply.Barcode))
            {
                operation.Supply.Id = operation.EntityId == Guid.Empty ? Guid.NewGuid() : operation.EntityId;
                db.CatalogItems.Add(operation.Supply);
            }
        }
        else if (operation.Entity == "HouseholdAdmit" && operation.Admit != null)
        {
            var field = new FieldOperationsService(db);
            var household = new Household
            {
                Id = operation.EntityId == Guid.Empty ? Guid.NewGuid() : operation.EntityId,
                ShelterId = operation.Admit.ShelterId,
                Name = operation.Admit.Name.Trim(),
                ConsentRecorded = operation.Admit.ConsentRecorded,
                PetCount = Math.Max(0, operation.Admit.PetCount),
                NeedsAccessibleArea = operation.Admit.NeedsAccessibleArea,
                Members = (operation.Admit.Members ?? new List<MemberSync>()).Select(m => new HouseholdMember
                {
                    Id = Guid.NewGuid(),
                    FullName = m.FullName.Trim(),
                    DocumentNumber = string.IsNullOrWhiteSpace(m.DocumentNumber) ? null : m.DocumentNumber.Trim(),
                    AgeYears = m.AgeYears,
                    IsPcd = m.IsPcd,
                    IsPregnant = m.IsPregnant,
                    IsLactating = m.IsLactating,
                    IsInfant = m.IsInfant || m.AgeYears is < 2,
                    IsAdolescent = m.IsAdolescent || m.AgeYears is >= 12 and < 18,
                    HasChronicCondition = m.HasChronicCondition,
                    NeedsControlledMedication = m.NeedsControlledMedication
                }).ToList()
            };
            var result = await field.AdmitHouseholdAsync(household);
            if (!result.Ok) return Results.BadRequest(result.Message);
        }
        else if (operation.Entity == "HouseholdDischarge" && operation.Discharge != null)
        {
            var field = new FieldOperationsService(db);
            var result = await field.DischargeHouseholdAsync(operation.Discharge.HouseholdId, operation.Discharge.ExitPath ?? "", operation.Discharge.HousingDestination);
            if (!result.Ok) return Results.BadRequest(result.Message);
        }
        else if (operation.Entity == "Occurrence" && operation.Occurrence != null)
        {
            var field = new FieldOperationsService(db);
            await field.AddOccurrenceAsync(operation.Occurrence.ShelterId, operation.Occurrence.Kind ?? "Geral", operation.Occurrence.Description);
        }
        else if (operation.Entity == "Referral" && operation.Referral != null)
        {
            var field = new FieldOperationsService(db);
            await field.AddReferralAsync(operation.Referral.ShelterId, operation.Referral.HouseholdMemberId, operation.Referral.Destination, operation.Referral.Reason);
        }
        else if (operation.Entity == "TeamMember" && operation.Team != null)
        {
            var field = new FieldOperationsService(db);
            await field.AddTeamAsync(operation.Team.ShelterId, operation.Team.FullName, operation.Team.Role ?? "Voluntário");
        }
        else if (operation.Entity == "KitDelivery" && operation.KitDelivery != null)
        {
            var field = new FieldOperationsService(db);
            var who = string.IsNullOrWhiteSpace(batch.DeviceId) ? "sync" : batch.DeviceId;
            var result = await field.DeliverKitAsync(operation.KitDelivery.ShelterId, operation.KitDelivery.KitId, operation.KitDelivery.FamilyName, who);
            if (!result.Ok) return Results.BadRequest(result.Message);
        }
        else if (operation.Entity == "ShelterInspection" && operation.Inspection != null)
        {
            var inspections = new ShelterInspectionService(db);
            var shelterId = operation.EntityId == Guid.Empty ? Guid.NewGuid() : operation.EntityId;
            var result = await inspections.SaveAsync(shelterId, operation.Inspection);
            if (!result.Ok) return Results.BadRequest(result.Message);
        }

        db.SyncQueues.Add(new SyncQueue
        {
            Id = Guid.NewGuid(),
            EntityName = operation.Entity,
            EntityId = operation.EntityId,
            OperationType = OperationType.Create,
            PayloadJson = operation.IdempotencyKey,
            CreatedAt = DateTime.Now,
            Status = SyncStatus.Synced,
            Attempts = 1,
            IdempotencyKey = operation.IdempotencyKey,
            Channel = SyncChannel.Cloud,
            DeviceId = string.IsNullOrWhiteSpace(batch.DeviceId) ? "tablet" : batch.DeviceId
        });
        applied.Add(operation.IdempotencyKey);
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { applied, duplicated });
});

app.MapFallbackToFile("index.html");
app.Run("http://0.0.0.0:5080");

static string? ReadToken(HttpRequest request)
{
    var header = request.Headers.Authorization.ToString();
    if (!string.IsNullOrWhiteSpace(header) && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        return header["Bearer ".Length..].Trim();
    if (request.Headers.TryGetValue("X-Session-Token", out var custom))
        return custom.ToString();
    return null;
}

static async Task<AuthSession?> CurrentSession(HttpRequest request, RedeAbrigoDbContext db)
{
    var token = ReadToken(request);
    if (string.IsNullOrWhiteSpace(token)) return null;
    var session = await db.AuthSessions.Include(s => s.User!).ThenInclude(u => u.AccessProfile)
        .FirstOrDefaultAsync(s => s.Token == token);
    if (session == null || session.ExpiresAt < DateTime.Now || session.User == null || !session.User.IsActive)
        return null;
    return session;
}

static async Task<(AuthSession? Session, IResult? Error)> RequirePermission(HttpRequest request, RedeAbrigoDbContext db, Func<AccessProfile, bool> rule)
{
    var session = await CurrentSession(request, db);
    if (session?.User?.AccessProfile == null) return (null, Results.Unauthorized());
    if (!rule(session.User.AccessProfile)) return (null, Results.Json("Sem permissão para esta área.", statusCode: 403));
    return (session, null);
}

static object AuthPayload(AppUser user, AccessProfile profile, string token) => new
{
    token,
    user = ToUserResponse(user, profile),
    permissions = ToProfileResponse(profile)
};

static object ToProfileResponse(AccessProfile profile) => new
{
    profile.Id,
    profile.Name,
    profile.Description,
    profile.CanManageUsers,
    profile.CanManageMunicipality,
    profile.CanManageShelters,
    profile.CanManageSupporters,
    profile.CanManageSupplies,
    profile.CanManageStock,
    profile.CanUseField,
    profile.IsActive
};

static object ToUserResponse(AppUser user, AccessProfile? profile) => new
{
    user.Id,
    user.Name,
    user.Login,
    user.Organ,
    user.AccessProfileId,
    profileName = profile?.Name,
    user.IsActive,
    user.CreatedAt
};

static AccessProfile ApplyProfile(AccessProfile profile, ProfileWrite input)
{
    profile.Name = input.Name.Trim();
    profile.Description = input.Description?.Trim() ?? "";
    profile.CanManageUsers = input.CanManageUsers;
    profile.CanManageMunicipality = input.CanManageMunicipality;
    profile.CanManageShelters = input.CanManageShelters;
    profile.CanManageSupporters = input.CanManageSupporters;
    profile.CanManageSupplies = input.CanManageSupplies;
    profile.CanManageStock = input.CanManageStock;
    profile.CanUseField = input.CanUseField;
    profile.IsActive = input.IsActive;
    return profile;
}

static async Task<string?> ValidateUser(UserWrite input, RedeAbrigoDbContext db, Guid? currentId)
{
    if (string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.Login))
        return "Informe o nome e o login.";
    if (currentId == null && string.IsNullOrWhiteSpace(input.Password))
        return "Informe a senha do novo usuário.";
    if (!await db.AccessProfiles.AnyAsync(p => p.Id == input.AccessProfileId && p.IsActive))
        return "Escolha um perfil de acesso ativo.";
    if (await db.Users.AnyAsync(u => u.Login == input.Login.Trim() && u.Id != currentId))
        return "Esse login já está em uso.";
    return null;
}

static async Task<PlanningStandards> StandardsOf(RedeAbrigoDbContext db)
{
    var city = await db.Municipalities.FirstOrDefaultAsync();
    if (city == null) return new PlanningStandards();
    return new PlanningStandards
    {
        SquareMetersPerPerson = city.SquareMetersPerPerson,
        PlanningDays = city.PlanningDays,
        PeoplePerSink = city.PeoplePerSink,
        PeoplePerToilet = city.PeoplePerToilet,
        PeoplePerShower = city.PeoplePerShower,
        WaterLitersPerPersonPerDay = city.WaterLitersPerPersonPerDay
    };
}

static async Task<string?> ValidateShelter(ShelterWrite input, RedeAbrigoDbContext db, PlanningStandards standards)
{
    if (string.IsNullOrWhiteSpace(input.Name)) return "Informe o nome do abrigo.";
    if (input.ShelterTypeId == Guid.Empty || !await db.ShelterTypes.AnyAsync(t => t.Id == input.ShelterTypeId))
        return "Escolha o tipo de abrigo.";
    if (input.AreaM2 < 0) return "A área não pode ser negativa.";
    if (!Enum.TryParse<ShelterPhase>(input.Phase, out _)) return "Situação do abrigo inválida.";
    if (input.Layout != null && (input.Layout.Showers < 0 || input.Layout.Sinks < 0 || input.Layout.Infants < 0))
        return "As quantidades do abrigo não podem ser negativas.";
    try
    {
        ShelterPlanningService.Calculate(new PlanningInput
        {
            AreaSquareMeters = input.AreaM2,
            ManualCapacity = input.ManualCapacity,
            CapacityJustification = input.CapacityJustification,
            Standards = standards
        });
    }
    catch (ArgumentException error)
    {
        return error.Message;
    }
    return null;
}

static void ApplyShelter(Shelter shelter, ShelterWrite input, PlanningStandards standards)
{
    var plan = ShelterPlanningService.Calculate(new PlanningInput
    {
        AreaSquareMeters = input.AreaM2,
        Occupancy = shelter.CurrentOccupancy,
        ManualCapacity = input.ManualCapacity,
        CapacityJustification = input.CapacityJustification,
        Standards = standards
    });
    shelter.Name = input.Name.Trim();
    shelter.ShelterTypeId = input.ShelterTypeId;
    shelter.Phase = Enum.Parse<ShelterPhase>(input.Phase);
    shelter.Address = input.Address?.Trim() ?? "";
    shelter.City = input.City?.Trim() ?? "";
    shelter.District = input.District?.Trim() ?? "";
    shelter.ResponsibleName = input.ResponsibleName?.Trim() ?? "";
    shelter.Phone = input.Phone?.Trim() ?? "";
    shelter.AreaM2 = input.AreaM2;
    shelter.Toilets = input.Toilets;
    shelter.IsRiskArea = input.IsRiskArea;
    shelter.Notes = input.Notes?.Trim() ?? "";
    shelter.CapacityJustification = plan.AdjustmentJustification;
    shelter.MaxCapacity = plan.AppliedCapacity;
    if (input.Latitude is >= -90 and <= 90) shelter.Latitude = input.Latitude;
    if (input.Longitude is >= -180 and <= 180) shelter.Longitude = input.Longitude;
}

static void UpsertLayout(RedeAbrigoDbContext db, Guid shelterId, ShelterLayoutWrite? input)
{
    if (input == null) return;
    var current = db.ShelterLayouts.Local.FirstOrDefault(l => l.ShelterId == shelterId) ?? db.ShelterLayouts.Find(shelterId);
    if (current == null)
    {
        current = new ShelterLayout { ShelterId = shelterId };
        db.ShelterLayouts.Add(current);
    }
    current.RoomReception = input.RoomReception;
    current.RoomDormitory = input.RoomDormitory;
    current.RoomDining = input.RoomDining;
    current.RoomHealth = input.RoomHealth;
    current.RoomStorage = input.RoomStorage;
    current.RoomRecreation = input.RoomRecreation;
    current.Showers = input.Showers;
    current.Sinks = input.Sinks;
    current.Infants = input.Infants;
    current.IsAccessible = input.IsAccessible;
    current.HasVentilation = input.HasVentilation;
    current.HasPotableWater = input.HasPotableWater;
    current.HasPower = input.HasPower;
    current.KeepsFamiliesTogether = input.KeepsFamiliesTogether;
    current.HasReducedMobility = input.HasReducedMobility;
    current.HasHealthIsolation = input.HasHealthIsolation;
    current.HasSecurityLighting = input.HasSecurityLighting;
}

static void UpsertProfile(RedeAbrigoDbContext db, Shelter shelter, ShelterWrite input, PlanningStandards standards)
{
    var profile = db.ShelterProfiles.Local.FirstOrDefault(p => p.ShelterId == shelter.Id) ?? db.ShelterProfiles.Find(shelter.Id);
    if (profile == null)
    {
        profile = new ShelterProfile { ShelterId = shelter.Id, ActivatedAt = default };
        db.ShelterProfiles.Add(profile);
    }
    profile.AreaSquareMeters = (int)Math.Floor(input.AreaM2);
    profile.Toilets = input.Toilets;
    profile.IsRiskArea = input.IsRiskArea;
    profile.IsPreApproved = input.IsPreApproved || shelter.Phase is ShelterPhase.Planejado or ShelterPhase.Ativo;
    profile.SquareMetersPerPerson = standards.SquareMetersPerPerson;
    profile.PlanningDays = standards.PlanningDays;
    profile.ManualCapacity = input.ManualCapacity;
    profile.CapacityJustification = shelter.CapacityJustification;
    profile.IsAccessible = input.Layout?.IsAccessible ?? profile.IsAccessible;
    profile.HasPotableWater = input.Layout?.HasPotableWater ?? profile.HasPotableWater;
    profile.HasPower = input.Layout?.HasPower ?? profile.HasPower;
    profile.HasSanitation = input.Toilets > 0 || (input.Layout?.Sinks ?? 0) > 0 || (input.Layout?.Showers ?? 0) > 0;
    profile.HasPrivacy = (input.Layout?.KeepsFamiliesTogether ?? false) || profile.HasPrivacy;
    profile.HasSecurity = input.Layout?.HasSecurityLighting ?? profile.HasSecurity;
    profile.HasHealthService = input.HasHealthService || (input.Layout?.HasHealthIsolation ?? profile.HasHealthService);
    profile.HasFoodService = input.HasFoodService;
    profile.HasPsychosocialSupport = input.HasPsychosocialSupport;
    profile.HasCommunityBoard = input.HasCommunityBoard;
    profile.ContingencyNote = input.ContingencyNote?.Trim();
    profile.CoeContact = input.CoeContact?.Trim();
    profile.IntermunicipalNote = input.IntermunicipalNote?.Trim();
    profile.EventStartedAt = input.EventStartedAt;
    profile.PlannedDeactivationAt = input.PlannedDeactivationAt;
    profile.ActivationTargetHours = input.ActivationTargetHours is > 0 ? input.ActivationTargetHours.Value : 48;
    profile.AccessibleBeds = input.AccessibleBeds ?? profile.AccessibleBeds;
    profile.PetSpaces = input.PetSpaces ?? profile.PetSpaces;
}

static async Task<(decimal Water, int Mattresses, int Blankets, int Hygiene, int Baskets)> StockOnHand(RedeAbrigoDbContext db, Guid? shelterId)
{
    if (shelterId == null || shelterId == Guid.Empty) return (0, 0, 0, 0, 0);
    var rows = await db.StockBalances.Include(b => b.CatalogItem).Where(b => b.ShelterId == shelterId).ToListAsync();
    int Sum(Func<CatalogItem, bool> match) => rows.Where(row => match(row.CatalogItem)).Sum(row => row.Quantity);
    return (
        Sum(item => item.Category == "Água" || item.Name.Contains("água", StringComparison.OrdinalIgnoreCase)),
        Sum(item => item.Name.Contains("colchonete", StringComparison.OrdinalIgnoreCase)),
        Sum(item => item.Name.Contains("cobertor", StringComparison.OrdinalIgnoreCase)),
        Sum(item => item.Category == "Higiene"),
        Sum(item => item.Category == "Alimento"));
}

static DimensionInput ToDimensionInput(DimensionRequest input, PlanningStandards standards, (decimal Water, int Mattresses, int Blankets, int Hygiene, int Baskets) stock) => new()
{
    Planning = new PlanningInput
    {
        AreaSquareMeters = input.AreaM2,
        ManualCapacity = input.ManualCapacity,
        CapacityJustification = input.CapacityJustification,
        Standards = standards
    },
    ToiletsOnSite = input.Toilets,
    SinksOnSite = input.Sinks,
    ShowersOnSite = input.Showers,
    Infants = input.Infants,
    HasPower = input.HasPower,
    HasPotableWater = input.HasPotableWater,
    HasSecurityLighting = input.HasSecurityLighting,
    WaterLitersOnHand = stock.Water,
    MattressesOnHand = stock.Mattresses,
    BlanketsOnHand = stock.Blankets,
    HygieneKitsOnHand = stock.Hygiene,
    FoodBasketsOnHand = stock.Baskets
};

static async Task ReplaceSupporters(RedeAbrigoDbContext db, Guid shelterId, Guid[]? supporterIds)
{
    var current = await db.ShelterSupporters.Where(l => l.ShelterId == shelterId).ToListAsync();
    db.ShelterSupporters.RemoveRange(current);
    foreach (var supporterId in (supporterIds ?? Array.Empty<Guid>()).Distinct())
    {
        if (await db.Supporters.AnyAsync(s => s.Id == supporterId))
            db.ShelterSupporters.Add(new ShelterSupporterLink { ShelterId = shelterId, SupporterId = supporterId });
    }
}

static object ToShelterResponse(Shelter shelter, Guid[] supporterIds, ShelterLayout? layout, PlanningStandards standards, ShelterProfile? profile = null, ShelterInspection? inspection = null)
{
    var estimated = shelter.AreaM2 <= 0 ? 0 : (int)Math.Floor(shelter.AreaM2 / standards.SquareMetersPerPerson);
    return new
    {
        shelter.Id,
        shelter.Name,
        shelter.ShelterTypeId,
        typeName = shelter.ShelterType?.Name,
        installation = shelter.ShelterType?.Installation,
        phase = shelter.Phase.ToString(),
        shelter.Address,
        shelter.City,
        shelter.District,
        shelter.ResponsibleName,
        shelter.Phone,
        shelter.AreaM2,
        shelter.Toilets,
        shelter.IsRiskArea,
        shelter.Notes,
        shelter.MaxCapacity,
        shelter.CurrentOccupancy,
        estimatedCapacity = estimated,
        shelter.CapacityJustification,
        shelter.Latitude,
        shelter.Longitude,
        floorPlanPath = shelter.FloorPlanPath,
        aptitude = inspection?.Aptitude.ToString() ?? "Pendente",
        aptitudeSummary = inspection?.Summary,
        supporterIds,
        profile = profile == null ? null : new
        {
            profile.IsPreApproved,
            profile.EventStartedAt,
            profile.ActivatedAt,
            profile.FirstAdmissionAt,
            profile.PlannedDeactivationAt,
            profile.DeactivatedAt,
            profile.ActivationTargetHours,
            profile.ContingencyNote,
            profile.CoeContact,
            profile.IntermunicipalNote,
            profile.HasFoodService,
            profile.HasHealthService,
            profile.HasPsychosocialSupport,
            profile.HasCommunityBoard,
            profile.AccessibleBeds,
            profile.PetSpaces
        },
        layout = layout == null ? null : new
        {
            layout.RoomReception,
            layout.RoomDormitory,
            layout.RoomDining,
            layout.RoomHealth,
            layout.RoomStorage,
            layout.RoomRecreation,
            layout.Showers,
            layout.Sinks,
            layout.Infants,
            layout.IsAccessible,
            layout.HasVentilation,
            layout.HasPotableWater,
            layout.HasPower,
            layout.KeepsFamiliesTogether,
            layout.HasReducedMobility,
            layout.HasHealthIsolation,
            layout.HasSecurityLighting
        },
        shelter.CreatedAt
    };
}

static SyncQueue Queue(string entity, Guid id, string key, string payload) => new()
{
    Id = Guid.NewGuid(),
    EntityName = entity,
    EntityId = id,
    OperationType = OperationType.Create,
    PayloadJson = payload,
    CreatedAt = DateTime.Now,
    Status = SyncStatus.Synced,
    Attempts = 1,
    IdempotencyKey = key,
    Channel = SyncChannel.Cloud,
    DeviceId = "api"
};

public record ShelterLayoutWrite(int RoomReception, int RoomDormitory, int RoomDining, int RoomHealth, int RoomStorage, int RoomRecreation, int Showers, int Sinks, int Infants, bool IsAccessible, bool HasVentilation, bool HasPotableWater, bool HasPower, bool KeepsFamiliesTogether, bool HasReducedMobility, bool HasHealthIsolation, bool HasSecurityLighting);
public record ShelterWrite(
    string Name,
    Guid ShelterTypeId,
    string Phase,
    string? Address,
    string? City,
    string? District,
    string? ResponsibleName,
    string? Phone,
    decimal AreaM2,
    int Toilets,
    bool IsRiskArea,
    string? Notes,
    int? ManualCapacity,
    string? CapacityJustification,
    Guid[]? SupporterIds,
    ShelterLayoutWrite? Layout = null,
    double? Latitude = null,
    double? Longitude = null,
    bool IsPreApproved = false,
    bool HasFoodService = false,
    bool HasHealthService = false,
    bool HasPsychosocialSupport = false,
    bool HasCommunityBoard = false,
    string? ContingencyNote = null,
    string? CoeContact = null,
    string? IntermunicipalNote = null,
    DateTime? EventStartedAt = null,
    DateTime? PlannedDeactivationAt = null,
    int? ActivationTargetHours = 48,
    int? AccessibleBeds = null,
    int? PetSpaces = null);
public record DimensionRequest(decimal AreaM2, int? ManualCapacity, string? CapacityJustification, int Toilets, int Showers, int Sinks, int Infants, bool HasPower, bool HasPotableWater, bool HasSecurityLighting, Guid? ShelterId);
public record StockWrite(Guid ShelterId, Guid CatalogItemId, int Quantity, bool Inbound, int MinimumThreshold, string? Reason);
public record SyncBatch(string? DeviceId, List<SyncOperation>? Operations);
public record SyncOperation(
    string IdempotencyKey,
    string Entity,
    Guid EntityId,
    ShelterWrite? Shelter,
    Supporter? Supporter,
    CatalogItem? Supply,
    Municipality? Municipality = null,
    AdmitSync? Admit = null,
    DischargeSync? Discharge = null,
    OccurrenceSync? Occurrence = null,
    ReferralSync? Referral = null,
    TeamSync? Team = null,
    KitDeliverySync? KitDelivery = null,
    InspectionWrite? Inspection = null);
public record MemberSync(string FullName, string? DocumentNumber, int? AgeYears, bool IsPcd, bool IsPregnant, bool IsLactating, bool IsInfant, bool IsAdolescent, bool HasChronicCondition, bool NeedsControlledMedication);
public record AdmitSync(Guid ShelterId, string Name, bool ConsentRecorded, int PetCount, bool NeedsAccessibleArea, List<MemberSync>? Members);
public record DischargeSync(Guid HouseholdId, string? ExitPath, string? HousingDestination = null);
public record OccurrenceSync(Guid ShelterId, string? Kind, string Description);
public record ReferralSync(Guid ShelterId, Guid? HouseholdMemberId, string Destination, string Reason);
public record TeamSync(Guid ShelterId, string FullName, string? Role);
public record KitDeliverySync(Guid ShelterId, Guid KitId, string FamilyName);
public record LoginRequest(string Login, string Password);
public record ProfileWrite(string Name, string? Description, bool CanManageUsers, bool CanManageMunicipality, bool CanManageShelters, bool CanManageSupporters, bool CanManageSupplies, bool CanManageStock, bool CanUseField, bool IsActive);
public record UserWrite(string Name, string Login, string? Password, string? Organ, Guid AccessProfileId, bool IsActive);
