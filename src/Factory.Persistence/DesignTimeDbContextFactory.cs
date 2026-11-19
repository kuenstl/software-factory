using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Factory.Persistence;

/// <summary>Lets <c>dotnet ef migrations add</c> create the context without starting the web host.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<FactoryDbContext>
{
  public FactoryDbContext CreateDbContext(string[] args) =>
    new(new DbContextOptionsBuilder<FactoryDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
