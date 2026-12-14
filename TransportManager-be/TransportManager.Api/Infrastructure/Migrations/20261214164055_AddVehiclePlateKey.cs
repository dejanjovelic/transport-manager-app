using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransportManager.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVehiclePlateKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RegistrationPlateKey",
                table: "Vehicles",
                type: "TEXT",
                maxLength: 15,
                nullable: false,
                computedColumnSql: "replace(replace(\"RegistrationPlate\", ' ', ''), '-', '')",
                stored: false);

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_RegistrationPlateKey",
                table: "Vehicles",
                column: "RegistrationPlateKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vehicles_RegistrationPlateKey",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "RegistrationPlateKey",
                table: "Vehicles");
        }
    }
}
