using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using EventHub.Api;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("DefaultConnection")!;
builder.Services.AddDbContext<AppDb>(o => o.UseSqlServer(connection));
var frontendOrigin = builder.Configuration["Frontend:Origin"] ?? "http://localhost:5173";
builder.Services.AddCors(o => o.AddPolicy("frontend", p => p.WithOrigins(frontendOrigin).AllowAnyHeader().AllowAnyMethod()));
var jwtKey = builder.Configuration["Jwt:Key"]!;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o => {
    o.TokenValidationParameters = new TokenValidationParameters { ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true, ValidIssuer = builder.Configuration["Jwt:Issuer"], ValidAudience = builder.Configuration["Jwt:Audience"], IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)), ClockSkew = TimeSpan.FromSeconds(30) };
});
builder.Services.AddAuthorization(o => { o.AddPolicy("Admins", p => p.RequireRole("SuperAdmin")); o.AddPolicy("Managers", p => p.RequireRole("SuperAdmin", "Organiser")); o.AddPolicy("Participants", p => p.RequireRole("Participant")); });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
var app = builder.Build();
app.UseSwagger(); app.UseSwaggerUI(); app.UseCors("frontend"); app.UseAuthentication(); app.UseAuthorization();

using (var scope = app.Services.CreateScope()) {
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    await db.Database.EnsureCreatedAsync();
    if (!await db.Users.AnyAsync(u => u.Role == "SuperAdmin")) {
        var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var admin = new User { Name = cfg["AdminSeed:Name"]!, Email = cfg["AdminSeed:Email"]!.ToLower(), Role = "SuperAdmin", CreatedAt = DateTime.UtcNow };
        admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, cfg["AdminSeed:Password"]!);
        db.Users.Add(admin); await db.SaveChangesAsync();
    }
}

app.MapGet("/api/health", () => Results.Ok(new { status = "healthy", app = "EventHub API" }));

app.MapPost("/api/auth/register", async (RegisterRequest req, AppDb db) => {
    if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Email) || req.Password.Length < 8) return Results.BadRequest(new { message = "Name, email and password (minimum 8 characters) are required." });
    var email = req.Email.Trim().ToLower();
    if (await db.Users.AnyAsync(x => x.Email == email)) return Results.Conflict(new { message = "An account with this email already exists." });
    var user = new User { Name = req.Name.Trim(), Email = email, Role = "Participant", CreatedAt = DateTime.UtcNow };
    user.PasswordHash = new PasswordHasher<User>().HashPassword(user, req.Password);
    db.Users.Add(user); await db.SaveChangesAsync();
    return Results.Ok(new { token = CreateToken(user, builder.Configuration), user = SafeUser(user) });
});
app.MapPost("/api/auth/login", async (LoginRequest req, AppDb db) => {
    var user = await db.Users.SingleOrDefaultAsync(x => x.Email == req.Email.Trim().ToLower());
    if (user is null || new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, req.Password) == PasswordVerificationResult.Failed) return Results.Unauthorized();
    return Results.Ok(new { token = CreateToken(user, builder.Configuration), user = SafeUser(user) });
});

app.MapGet("/api/events", async (ClaimsPrincipal principal, AppDb db) => {
    var isManager = principal.IsInRole("SuperAdmin") || principal.IsInRole("Organiser");
    var q = db.Events.AsNoTracking().AsQueryable();
    if (!isManager) q = q.Where(e => e.Status == "Published" && e.StartDate >= DateTime.UtcNow.AddDays(-1));
    var events = await q.OrderBy(e => e.StartDate).Select(e => new { e.Id, e.Title, e.Description, e.Category, e.Venue, e.StartDate, e.EndDate, e.Capacity, e.Status, e.OrganiserId, booked = e.Bookings.Count(b => b.Status == "Confirmed"), waitlisted = e.Bookings.Count(b => b.Status == "Waitlisted") }).ToListAsync();
    return Results.Ok(events);
}).AllowAnonymous();
app.MapGet("/api/events/{id:int}", async (int id, AppDb db) => {
    var e = await db.Events.Include(x => x.Bookings).FirstOrDefaultAsync(x => x.Id == id);
    return e is null ? Results.NotFound() : Results.Ok(new { e.Id, e.Title, e.Description, e.Category, e.Venue, e.StartDate, e.EndDate, e.Capacity, e.Status, booked = e.Bookings.Count(b => b.Status == "Confirmed") });
}).AllowAnonymous();
app.MapPost("/api/events", async (EventRequest req, ClaimsPrincipal user, AppDb db) => {
    if (req.Capacity < 1 || req.StartDate >= req.EndDate) return Results.BadRequest(new { message = "Capacity must be positive and end date must follow start date." });
    var e = new EventItem { Title = req.Title.Trim(), Description = req.Description, Category = req.Category, Venue = req.Venue, StartDate = req.StartDate, EndDate = req.EndDate, Capacity = req.Capacity, Status = "Draft", OrganiserId = UserId(user) };
    db.Events.Add(e); await db.SaveChangesAsync(); return Results.Created($"/api/events/{e.Id}", e);
}).RequireAuthorization("Managers");
app.MapPut("/api/events/{id:int}", async (int id, EventRequest req, ClaimsPrincipal user, AppDb db) => {
    var e = await db.Events.FindAsync(id); if (e is null) return Results.NotFound();
    if (!user.IsInRole("SuperAdmin") && e.OrganiserId != UserId(user)) return Results.Forbid();
    if (req.Capacity < await db.Bookings.CountAsync(b => b.EventId == id && b.Status == "Confirmed")) return Results.BadRequest(new { message = "Capacity cannot be lower than confirmed bookings." });
    e.Title=req.Title.Trim(); e.Description=req.Description; e.Category=req.Category; e.Venue=req.Venue; e.StartDate=req.StartDate; e.EndDate=req.EndDate; e.Capacity=req.Capacity; await db.SaveChangesAsync(); return Results.Ok(e);
}).RequireAuthorization("Managers");
app.MapPut("/api/events/{id:int}/publish", async (int id, ClaimsPrincipal user, AppDb db) => {
    var e=await db.Events.FindAsync(id); if(e is null)return Results.NotFound(); if(!user.IsInRole("SuperAdmin") && e.OrganiserId!=UserId(user))return Results.Forbid(); e.Status="Published"; await db.SaveChangesAsync(); return Results.Ok(new { message="Event published" });
}).RequireAuthorization("Managers");
app.MapDelete("/api/events/{id:int}", async (int id, ClaimsPrincipal user, AppDb db) => {
    var e=await db.Events.FindAsync(id); if(e is null)return Results.NotFound(); if(!user.IsInRole("SuperAdmin") && e.OrganiserId!=UserId(user))return Results.Forbid(); e.Status="Cancelled"; await db.SaveChangesAsync(); return Results.Ok(new { message="Event cancelled" });
}).RequireAuthorization("Managers");

app.MapPost("/api/bookings", async (BookRequest req, ClaimsPrincipal principal, AppDb db) => {
    await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
    var userId=UserId(principal); var e=await db.Events.Include(x=>x.Bookings).FirstOrDefaultAsync(x=>x.Id==req.EventId && x.Status=="Published");
    if(e is null)return Results.NotFound(new {message="Published event not found."});
    if(e.StartDate <= DateTime.UtcNow)return Results.BadRequest(new {message="Registration for this event is closed."});
    if(await db.Bookings.AnyAsync(b=>b.EventId==e.Id && b.UserId==userId && (b.Status=="Confirmed" || b.Status=="Waitlisted")))return Results.Conflict(new {message="You already have an active booking for this event."});
    var confirmed=e.Bookings.Count(b=>b.Status=="Confirmed"); var status=confirmed<e.Capacity ? "Confirmed" : "Waitlisted";
    var booking=new Booking { EventId=e.Id, UserId=userId, Status=status, CreatedAt=DateTime.UtcNow, QueuePosition=status=="Waitlisted" ? await db.Bookings.CountAsync(b=>b.EventId==e.Id && b.Status=="Waitlisted")+1 : null };
    db.Bookings.Add(booking); await db.SaveChangesAsync(); db.Notifications.Add(new Notification { UserId=userId, Title=status=="Confirmed"?"Booking confirmed":"Added to waitlist", Message=$"Your registration for {e.Title} is {status.ToLower()}.", CreatedAt=DateTime.UtcNow }); await db.SaveChangesAsync(); await tx.CommitAsync();
    return Results.Ok(new {booking.Id, booking.EventId, booking.Status, booking.QueuePosition, message=status=="Confirmed"?"Booking confirmed":"Event is full. You have been added to the waitlist."});
}).RequireAuthorization("Participants");
app.MapGet("/api/bookings/my", async (ClaimsPrincipal principal, AppDb db) => {
    var id=UserId(principal); var rows=await db.Bookings.Where(b=>b.UserId==id).OrderByDescending(b=>b.CreatedAt).Select(b=>new {b.Id,b.EventId,b.Status,b.QueuePosition,b.CreatedAt, EventTitle=b.Event.Title, Venue=b.Event.Venue, StartDate=b.Event.StartDate}).ToListAsync(); return Results.Ok(rows);
}).RequireAuthorization();
app.MapPut("/api/bookings/{id:int}/cancel", async (int id, ClaimsPrincipal principal, AppDb db) => {
    await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
    var userId=UserId(principal); var b=await db.Bookings.Include(x=>x.Event).FirstOrDefaultAsync(x=>x.Id==id);
    if(b is null)return Results.NotFound(); if(b.UserId!=userId && !principal.IsInRole("SuperAdmin") && !(principal.IsInRole("Organiser") && b.Event.OrganiserId==userId))return Results.Forbid();
    if(b.Status is "Cancelled" or "Attended")return Results.BadRequest(new {message="This booking cannot be cancelled."});
    var wasConfirmed=b.Status=="Confirmed"; b.Status="Cancelled";
    if(wasConfirmed){var next=await db.Bookings.Where(x=>x.EventId==b.EventId && x.Status=="Waitlisted").OrderBy(x=>x.CreatedAt).FirstOrDefaultAsync(); if(next is not null){next.Status="Confirmed";next.QueuePosition=null;db.Notifications.Add(new Notification {UserId=next.UserId,Title="A seat is available",Message=$"You have been promoted from the waitlist for {b.Event.Title}.",CreatedAt=DateTime.UtcNow});}}
    db.Notifications.Add(new Notification {UserId=b.UserId,Title="Booking cancelled",Message=$"Your booking for {b.Event.Title} was cancelled.",CreatedAt=DateTime.UtcNow}); await db.SaveChangesAsync(); await tx.CommitAsync(); return Results.Ok(new {message="Booking cancelled. If a seat was freed, the next waitlisted participant has been promoted."});
}).RequireAuthorization();

app.MapGet("/api/notifications", async (ClaimsPrincipal principal, AppDb db) => { var id=UserId(principal); return Results.Ok(await db.Notifications.Where(n=>n.UserId==id).OrderByDescending(n=>n.CreatedAt).Select(n=>new {n.Id,n.Title,n.Message,n.IsRead,n.CreatedAt}).ToListAsync()); }).RequireAuthorization();
app.MapPut("/api/notifications/{id:int}/read", async (int id, ClaimsPrincipal principal, AppDb db) => { var n=await db.Notifications.FirstOrDefaultAsync(x=>x.Id==id && x.UserId==UserId(principal)); if(n is null)return Results.NotFound(); n.IsRead=true; await db.SaveChangesAsync(); return Results.Ok(new {message="Notification marked as read."}); }).RequireAuthorization();
app.MapPut("/api/bookings/{id:int}/attendance", async (int id, ClaimsPrincipal principal, AppDb db) => { var b=await db.Bookings.Include(x=>x.Event).FirstOrDefaultAsync(x=>x.Id==id); if(b is null)return Results.NotFound(); if(!principal.IsInRole("SuperAdmin") && b.Event.OrganiserId!=UserId(principal))return Results.Forbid(); if(b.Status!="Confirmed")return Results.BadRequest(new {message="Only confirmed bookings can be marked attended."}); b.Status="Attended"; await db.SaveChangesAsync(); return Results.Ok(new {message="Attendance recorded."}); }).RequireAuthorization("Managers");

app.MapGet("/api/reports/dashboard", async (ClaimsPrincipal principal, AppDb db) => {
    var isAdmin=principal.IsInRole("SuperAdmin"); var userId=UserId(principal);
    var events=db.Events.AsQueryable(); if(!isAdmin)events=events.Where(e=>e.OrganiserId==userId);
    var eventIds=await events.Select(e=>e.Id).ToListAsync();
    var bookings=db.Bookings.Where(b=>eventIds.Contains(b.EventId));
    return Results.Ok(new { totalEvents=eventIds.Count, publishedEvents=await events.CountAsync(e=>e.Status=="Published"), totalBookings=await bookings.CountAsync(), confirmedBookings=await bookings.CountAsync(b=>b.Status=="Confirmed"), waitlisted=await bookings.CountAsync(b=>b.Status=="Waitlisted"), cancelled=await bookings.CountAsync(b=>b.Status=="Cancelled"), totalUsers=isAdmin?await db.Users.CountAsync():0, attendance=await bookings.CountAsync(b=>b.Status=="Attended") });
}).RequireAuthorization("Managers");
app.MapGet("/api/users", async (AppDb db) => Results.Ok(await db.Users.OrderBy(u=>u.Name).Select(u=>new {u.Id,u.Name,u.Email,u.Role,u.CreatedAt}).ToListAsync())).RequireAuthorization("Admins");
app.MapPut("/api/users/{id:int}/role", async (int id, RoleRequest req, AppDb db) => { if(!new[]{"SuperAdmin","Organiser","Participant"}.Contains(req.Role))return Results.BadRequest(new {message="Invalid role."}); var u=await db.Users.FindAsync(id);if(u is null)return Results.NotFound();u.Role=req.Role;await db.SaveChangesAsync();return Results.Ok(new {u.Id,u.Name,u.Email,u.Role}); }).RequireAuthorization("Admins");

app.Run();

static int UserId(ClaimsPrincipal p) => int.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);
static object SafeUser(User u) => new {u.Id,u.Name,u.Email,u.Role};
static string CreateToken(User user, IConfiguration cfg) {
    var claims=new[]{new Claim(ClaimTypes.NameIdentifier,user.Id.ToString()),new Claim(ClaimTypes.Name,user.Name),new Claim(ClaimTypes.Email,user.Email),new Claim(ClaimTypes.Role,user.Role)};
    var key=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"]!)); var token=new JwtSecurityToken(cfg["Jwt:Issuer"],cfg["Jwt:Audience"],claims,expires:DateTime.UtcNow.AddMinutes(double.Parse(cfg["Jwt:ExpiresMinutes"]!)),signingCredentials:new SigningCredentials(key,SecurityAlgorithms.HmacSha256)); return new JwtSecurityTokenHandler().WriteToken(token);
}

