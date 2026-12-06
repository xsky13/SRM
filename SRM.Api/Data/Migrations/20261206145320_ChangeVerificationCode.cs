using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SRM.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChangeVerificationCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Code",
                table: "VerificationCodes",
                newName: "Attempts");

            migrationBuilder.AddColumn<byte[]>(
                name: "CodeHash",
                table: "VerificationCodes",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CodeHash",
                table: "VerificationCodes");

            migrationBuilder.RenameColumn(
                name: "Attempts",
                table: "VerificationCodes",
                newName: "Code");
        }
    }
}
