using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SupplyGrid.Api.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddStockNeverBelowZero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_StockLevels_Quantity_NotNegative",
                table: "StockLevels",
                sql: "[Quantity] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StockLevels_Quantity_NotNegative",
                table: "StockLevels");
        }
    }
}
