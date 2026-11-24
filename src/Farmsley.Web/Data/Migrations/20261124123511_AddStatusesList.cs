using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Farmsley.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStatusesList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Statuses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    OnFarm = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Statuses", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Statuses_Name",
                table: "Statuses",
                column: "Name",
                unique: true);

            migrationBuilder.AddColumn<int>(
                name: "StatusId",
                table: "Animals",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            // Start the list with the four statuses the app had built in, then point each animal at its old one.
            // This runs before the Status column is dropped so nothing is lost.
            migrationBuilder.Sql("""
                INSERT INTO Statuses (Name, OnFarm) VALUES ('Active', 1), ('Sold', 0), ('Dead', 0), ('Culled', 0);
                UPDATE Animals SET StatusId = (SELECT s.Id FROM Statuses s WHERE s.Name = Animals.Status);
                """);

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Animals");

            migrationBuilder.CreateIndex(
                name: "IX_Animals_StatusId",
                table: "Animals",
                column: "StatusId");

            migrationBuilder.AddForeignKey(
                name: "FK_Animals_Statuses_StatusId",
                table: "Animals",
                column: "StatusId",
                principalTable: "Statuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "Animals",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            // Best effort: built-in names come back as they were; anything an admin added maps to Active or Sold by its flag.
            migrationBuilder.Sql("""
                UPDATE Animals SET Status = (
                    SELECT CASE WHEN s.Name IN ('Active', 'Sold', 'Dead', 'Culled') THEN s.Name
                                WHEN s.OnFarm = 1 THEN 'Active' ELSE 'Sold' END
                    FROM Statuses s WHERE s.Id = Animals.StatusId);
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Animals_Statuses_StatusId",
                table: "Animals");

            migrationBuilder.DropIndex(
                name: "IX_Animals_StatusId",
                table: "Animals");

            migrationBuilder.DropColumn(
                name: "StatusId",
                table: "Animals");

            migrationBuilder.DropTable(
                name: "Statuses");
        }
    }
}
