using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookIT.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingExclusionConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");
            migrationBuilder.Sql(@"
                ALTER TABLE bookings
                ADD EXCLUDE USING gist (
                    staff_id WITH =,
                    booking_date WITH =,
                    int8range(start_time_minutes, end_time_minutes, '[)') WITH &&
                )
                WHERE (status NOT IN ('Cancelled', 'NoShow'));
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE bookings DROP CONSTRAINT IF EXISTS bookings_staff_id_booking_date_int8range_excl;");
        }
    }
}
