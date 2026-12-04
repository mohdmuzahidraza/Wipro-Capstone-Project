using Microsoft.EntityFrameworkCore;

namespace EventHub.Api {
    public class AppDb(DbContextOptions<AppDb> options):DbContext(options) {
        public DbSet<User> Users=>Set<User>(); public DbSet<EventItem> Events=>Set<EventItem>(); public DbSet<Booking> Bookings=>Set<Booking>(); public DbSet<Notification> Notifications=>Set<Notification>();
        protected override void OnModelCreating(ModelBuilder b){b.Entity<User>().HasIndex(x=>x.Email).IsUnique();b.Entity<Booking>().HasOne(x=>x.Event).WithMany(x=>x.Bookings).HasForeignKey(x=>x.EventId);b.Entity<Booking>().HasOne(x=>x.User).WithMany(x=>x.Bookings).HasForeignKey(x=>x.UserId);b.Entity<EventItem>().HasOne(x=>x.Organiser).WithMany().HasForeignKey(x=>x.OrganiserId).OnDelete(DeleteBehavior.Restrict);b.Entity<Notification>().HasOne(x=>x.User).WithMany().HasForeignKey(x=>x.UserId).OnDelete(DeleteBehavior.Cascade);}
    }
    public class User {public int Id{get;set;} public string Name{get;set;}="";public string Email{get;set;}="";public string PasswordHash{get;set;}="";public string Role{get;set;}="Participant";public DateTime CreatedAt{get;set;} public List<Booking> Bookings{get;set;}=[];}
    public class EventItem {public int Id{get;set;}public string Title{get;set;}="";public string Description{get;set;}="";public string Category{get;set;}="General";public string Venue{get;set;}="";public DateTime StartDate{get;set;}public DateTime EndDate{get;set;}public int Capacity{get;set;}public string Status{get;set;}="Draft";public int OrganiserId{get;set;}public User? Organiser{get;set;}public List<Booking> Bookings{get;set;}=[];}
    public class Booking {public int Id{get;set;}public int EventId{get;set;}public EventItem Event{get;set;}=null!;public int UserId{get;set;}public User User{get;set;}=null!;public string Status{get;set;}="Confirmed";public int? QueuePosition{get;set;}public DateTime CreatedAt{get;set;}}
    public class Notification {public int Id{get;set;}public int UserId{get;set;}public User User{get;set;}=null!;public string Title{get;set;}="";public string Message{get;set;}="";public bool IsRead{get;set;}public DateTime CreatedAt{get;set;}}
    public record RegisterRequest(string Name,string Email,string Password); public record LoginRequest(string Email,string Password); public record EventRequest(string Title,string Description,string Category,string Venue,DateTime StartDate,DateTime EndDate,int Capacity); public record BookRequest(int EventId); public record RoleRequest(string Role);
}

