using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookIT.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceAtBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "price_at_booking",
                table: "bookings",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "price_at_booking",
                table: "bookings");
        }
    }
}
