using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SoulChallenge.Infrastructure;

public sealed class StoreFactory : IDesignTimeDbContextFactory<Store>
{
    public Store CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=soulchallenge;Username=soulchallenge";
        return new(new DbContextOptionsBuilder<Store>().UseNpgsql(connection).Options);
    }
}
