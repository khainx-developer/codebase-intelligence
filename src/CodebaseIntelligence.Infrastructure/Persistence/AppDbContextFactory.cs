using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CodebaseIntelligence.Infrastructure.Persistence;

/// <summary>Lets `dotnet ef` build the context without starting the API. The connection string is only used to pick the provider.</summary>
internal sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("CI_DESIGN_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=codebase_intelligence;Username=ci;Password=ci_dev_password";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options;
        return new AppDbContext(options);
    }
}
