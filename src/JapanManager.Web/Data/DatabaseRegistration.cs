using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Data;

public static class DatabaseRegistration
{
    public static IServiceCollection AddAppDatabase(
        this IServiceCollection services,
        IConfiguration configuration,
        string contentRootPath)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        var builder = new SqliteConnectionStringBuilder(connectionString);

        // A relative path would otherwise depend on the directory the app was started from.
        builder.DataSource = Path.GetFullPath(builder.DataSource, contentRootPath);

        // SQLite creates the database file, but not its folder.
        if (Path.GetDirectoryName(builder.DataSource) is { } directory)
        {
            Directory.CreateDirectory(directory);
        }

        return services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite(builder.ToString()));
    }
}
