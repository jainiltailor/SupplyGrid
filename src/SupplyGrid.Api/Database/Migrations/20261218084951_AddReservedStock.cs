using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SupplyGrid.Api.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddReservedStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Reserved",
                table: "StockLevels",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockLevels_Reserved_NotAboveQuantity",
                table: "StockLevels",
                sql: "[Reserved] <= [Quantity]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockLevels_Reserved_NotNegative",
                table: "StockLevels",
                sql: "[Reserved] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StockLevels_Reserved_NotAboveQuantity",
                table: "StockLevels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockLevels_Reserved_NotNegative",
                table: "StockLevels");

            migrationBuilder.DropColumn(
                name: "Reserved",
                table: "StockLevels");
        }
    }
}
