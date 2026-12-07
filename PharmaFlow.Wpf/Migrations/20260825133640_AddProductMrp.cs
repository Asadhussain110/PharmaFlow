using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PharmaFlow.Wpf.Migrations
{
    /// <inheritdoc />
    public partial class AddProductMrp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "MRP",
                table: "Products",
                type: "decimal(18,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MRP",
                table: "Products");
        }
    }
}
