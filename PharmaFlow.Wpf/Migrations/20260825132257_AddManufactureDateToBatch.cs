using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PharmaFlow.Wpf.Migrations
{
    /// <inheritdoc />
    public partial class AddManufactureDateToBatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ManufactureDate",
                table: "Batches",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManufactureDate",
                table: "Batches");
        }
    }
}
