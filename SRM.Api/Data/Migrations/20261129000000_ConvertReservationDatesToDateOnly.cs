using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SRM.Api.Data;

#nullable disable

namespace SRM.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261129000000_ConvertReservationDatesToDateOnly")]
    public partial class ConvertReservationDatesToDateOnly : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"ALTER TABLE ""Reservations"" DROP CONSTRAINT IF EXISTS ""no_overlapping_reservations"";");

            migrationBuilder.Sql(@"
                ALTER TABLE ""Reservations""
                ALTER COLUMN ""CheckInDate"" TYPE date
                USING (""CheckInDate"" AT TIME ZONE 'UTC')::date,
                ALTER COLUMN ""CheckOutDate"" TYPE date
                USING (""CheckOutDate"" AT TIME ZONE 'UTC')::date;
            ");

            migrationBuilder.Sql(@"
                ALTER TABLE ""Payments""
                ALTER COLUMN ""PendingCheckInDate"" TYPE date
                USING (CASE WHEN ""PendingCheckInDate"" IS NULL THEN NULL
                             ELSE (""PendingCheckInDate"" AT TIME ZONE 'UTC')::date END),
                ALTER COLUMN ""PendingCheckOutDate"" TYPE date
                USING (CASE WHEN ""PendingCheckOutDate"" IS NULL THEN NULL
                             ELSE (""PendingCheckOutDate"" AT TIME ZONE 'UTC')::date END);
            ");

            migrationBuilder.Sql(@"
                ALTER TABLE ""Reservations""
                ADD CONSTRAINT ""no_overlapping_reservations""
                EXCLUDE USING gist (
                    ""ApartmentId"" WITH =,
                    daterange(
                        ""CheckInDate"",
                        GREATEST(""CheckOutDate"", ""CheckInDate"" + 1),
                        '[)'
                    ) WITH &&
                )
                WHERE (""IsDeleted"" = false AND ""State"" IN (2, 3, 4));
            ");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"ALTER TABLE ""Reservations"" DROP CONSTRAINT IF EXISTS ""no_overlapping_reservations"";");

            migrationBuilder.Sql(@"
                ALTER TABLE ""Reservations""
                ALTER COLUMN ""CheckInDate"" TYPE timestamp with time zone
                USING (""CheckInDate""::timestamp AT TIME ZONE 'UTC'),
                ALTER COLUMN ""CheckOutDate"" TYPE timestamp with time zone
                USING (""CheckOutDate""::timestamp AT TIME ZONE 'UTC');
            ");

            migrationBuilder.Sql(@"
                ALTER TABLE ""Payments""
                ALTER COLUMN ""PendingCheckInDate"" TYPE timestamp with time zone
                USING (CASE WHEN ""PendingCheckInDate"" IS NULL THEN NULL
                             ELSE (""PendingCheckInDate""::timestamp AT TIME ZONE 'UTC') END),
                ALTER COLUMN ""PendingCheckOutDate"" TYPE timestamp with time zone
                USING (CASE WHEN ""PendingCheckOutDate"" IS NULL THEN NULL
                             ELSE (""PendingCheckOutDate""::timestamp AT TIME ZONE 'UTC') END);
            ");

            migrationBuilder.Sql(@"
                ALTER TABLE ""Reservations""
                ADD CONSTRAINT ""no_overlapping_reservations""
                EXCLUDE USING gist (
                    ""ApartmentId"" WITH =,
                    (daterange(
                        (""CheckInDate"" AT TIME ZONE 'UTC')::date,
                        GREATEST((""CheckOutDate"" AT TIME ZONE 'UTC')::date,
                                 (""CheckInDate"" AT TIME ZONE 'UTC')::date + 1),
                        '[)')) WITH &&
                )
                WHERE (""IsDeleted"" = false AND ""State"" IN (2, 3, 4));
            ");
        }
    }
}
