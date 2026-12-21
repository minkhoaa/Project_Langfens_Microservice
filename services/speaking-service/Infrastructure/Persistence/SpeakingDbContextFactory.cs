using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace speaking_service.Infrastructure.Persistence;

public class SpeakingDbContextFactory : IDesignTimeDbContextFactory<SpeakingDbContext>
{
    public SpeakingDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<SpeakingDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__speaking-db")
            ?? "Host=127.0.0.1;Port=1;Database=model_only;Username=unused;Password=unused")
        .Options);
}
