using Microsoft.EntityFrameworkCore;

namespace Neg.Api.Persistence;

public sealed class NegDbContext(DbContextOptions<NegDbContext> options) : DbContext(options)
{
}
