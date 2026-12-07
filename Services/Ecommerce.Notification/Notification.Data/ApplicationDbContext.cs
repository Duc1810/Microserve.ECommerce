

using Microsoft.EntityFrameworkCore;
using Notification.Data.Configurations;

namespace Notification.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
           : base(options) { }

        public DbSet<EmailDelivery> EmailDeliveries => Set<EmailDelivery>();

        public DbSet<Notification> Carts { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<EmailDelivery>().ToTable("email_deliveries")
                .HasIndex(row => new { row.Status, row.NextAttemptAt });

            modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        }
    }
}
