using Microsoft.EntityFrameworkCore;

namespace Notification.Data;

// Historical migration context retained for upgrading existing inbox data.
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options);
