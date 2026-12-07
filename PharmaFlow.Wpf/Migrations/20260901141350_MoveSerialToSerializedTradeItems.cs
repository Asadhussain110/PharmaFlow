using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PharmaFlow.Wpf.Migrations
{
    /// <inheritdoc />
    public partial class MoveSerialToSerializedTradeItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SerialNumber",
                table: "Products");

            migrationBuilder.CreateTable(
                name: "SerializedTradeItems",
                columns: table => new
                {
                    SerializedTradeItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BatchId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SerialNumber = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    RawGs1 = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    RecordedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SerializedTradeItems", x => x.SerializedTradeItemId);
                    table.ForeignKey(
                        name: "FK_SerializedTradeItems_Batches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "Batches",
                        principalColumn: "BatchId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SerializedTradeItems_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "ProductId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SerializedTradeItems_BatchId",
                table: "SerializedTradeItems",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_SerializedTradeItems_ProductId_SerialNumber",
                table: "SerializedTradeItems",
                columns: new[] { "ProductId", "SerialNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SerializedTradeItems");

            migrationBuilder.AddColumn<string>(
                name: "SerialNumber",
                table: "Products",
                type: "TEXT",
                maxLength: 100,
                nullable: true);
        }
    }
}
