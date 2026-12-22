using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SmartFitness.Infra.Persistence;

public sealed class SmartFitnessDbContextFactory : IDesignTimeDbContextFactory<SmartFitnessDbContext>
{
    private const string DefaultConnectionPlaceholder =
        "Host=localhost;Port=5432;Database=smart_fitness;Username=postgres;Password=password123";

    public SmartFitnessDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = DefaultConnectionPlaceholder;
        }

        var optionsBuilder = new DbContextOptionsBuilder<SmartFitnessDbContext>();
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsAssembly(typeof(SmartFitnessDbContext).Assembly.FullName));

        return new SmartFitnessDbContext(optionsBuilder.Options);
    }
}
