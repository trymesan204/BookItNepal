using BookIT.Persistence.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookIT.Persistence.Migrations;

[DbContext(typeof(BookItDbContext))]
[Migration("20261110000000_AddActiveFlags")]
public partial class AddActiveFlags : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_active",
            table: "services",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_active",
            table: "staff",
            type: "boolean",
            nullable: false,
            defaultValue: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "is_active", table: "services");
        migrationBuilder.DropColumn(name: "is_active", table: "staff");
    }
}
