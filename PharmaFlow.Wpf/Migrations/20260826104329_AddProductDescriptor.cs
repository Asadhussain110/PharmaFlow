using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PharmaFlow.Wpf.Migrations
{
    /// <inheritdoc />
    public partial class AddProductDescriptor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProductDescriptor",
                table: "Products",
                type: "TEXT",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProductDescriptor",
                table: "Products");
        }
    }
}
