using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229000000_InitialPersistence")]
public sealed class InitialPersistence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
