using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PharmaFlow.Wpf.Data
{
    public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext(string[] args)
        {
            AppPaths.EnsureAppDataFolder();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite($"Data Source={AppPaths.DatabasePath}")
                .Options;

            return new AppDbContext(options);
        }
    }
}
