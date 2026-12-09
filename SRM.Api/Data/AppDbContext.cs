using Microsoft.EntityFrameworkCore;
using SRM.Api.Models.Entities;

namespace SRM.Api.Data
{
    public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
    {
        public DbSet<Apartment> Apartments { get; set; }
        public DbSet<AppUser> AppUsers { get; set; }
        public DbSet<Image> Images { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<Reservation> Reservations { get; set; }
        //public DbSet<Ticket> Tickets { get; set; }
        public DbSet<VerificationCode> VerificationCodes { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // para no crear validar dos reservas al mismo tiempo
            modelBuilder.HasPostgresExtension("btree_gist");

            /* index hace la query mas rapida, se filtran los que estan eliminados */

            modelBuilder.Entity<AuditLog>(e =>
            {
                e.HasKey(a => a.Id);
                e.Property(a => a.Action).HasMaxLength(20).IsRequired();
                e.Property(a => a.EntityType).HasMaxLength(100).IsRequired();
                e.Property(a => a.EntityId).HasMaxLength(64).IsRequired();
                e.Property(a => a.UserEmail).HasMaxLength(254);
                e.Property(a => a.Changes).HasColumnType("jsonb");

                e.HasIndex(a => new { a.EntityType, a.EntityId }); // "historial de esta reserva"
                e.HasIndex(a => a.OccurredAt).IsDescending();      // listados, los más nuevos primero
                e.HasIndex(a => a.UserId);                         // "qué hizo este usuario"
            });

            // apartment
            modelBuilder.Entity<Apartment>().HasQueryFilter(r => !r.IsDeleted);

            modelBuilder.Entity<Apartment>()
                .HasIndex(r => r.IsDeleted)
                .HasFilter("\"IsDeleted\" = false");

            modelBuilder.Entity<Apartment>()
                .HasMany(a => a.Images)
                .WithOne(i => i.Apartment)
                .HasForeignKey(i => i.ApartmentId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Apartment>()
                .HasMany(a => a.Reservations)
                .WithOne(r => r.Apartment)
                .HasForeignKey(r => r.ApartmentId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);



            // image
            modelBuilder.Entity<Image>().HasQueryFilter(r => !r.IsDeleted);

            modelBuilder.Entity<Image>()
                .HasIndex(r => r.IsDeleted)
                .HasFilter("\"IsDeleted\" = false");


            // user
            modelBuilder.Entity<AppUser>().HasQueryFilter(r => !r.IsDeleted);

            modelBuilder.Entity<AppUser>()
                .HasIndex(u => u.Email)
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false");
                //.HasFilter("\"IsDeleted\" = false AND \"Usertype\" < 3");

            modelBuilder.Entity<AppUser>()
                .HasIndex(r => r.IsDeleted)
                .HasFilter("\"IsDeleted\" = false");

            modelBuilder.Entity<AppUser>()
                .HasMany(u => u.Reservations)
                .WithOne(r => r.AppUser)
                .HasForeignKey(r => r.AppUserId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AppUser>()
                .HasMany(u => u.Payments)
                .WithOne(p => p.AppUser)
                .HasForeignKey(p => p.AppUserId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);



            // reservation
            modelBuilder.Entity<Reservation>().HasQueryFilter(r => !r.IsDeleted);

            modelBuilder.Entity<Reservation>()
                .HasIndex(r => r.IsDeleted)
                .HasFilter("\"IsDeleted\" = false");

            modelBuilder.Entity<Reservation>()
                .HasMany(r => r.Payments)
                .WithOne(p => p.Reservation)
                .HasForeignKey(p => p.ReservationId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);



            // payment
            //modelBuilder.Entity<Payment>()
            //    .HasOne(p => p.Ticket)
            //    .WithOne(t => t.Payment)
            //    .HasForeignKey<Payment>(p => p.TicketId)
            //    .IsRequired(false);


            // vc
            modelBuilder.Entity<VerificationCode>(e =>
            {
                e.HasIndex(v => v.Email).IsUnique();
                e.Property(v => v.Email).HasMaxLength(254);
            });
        }
    }
}