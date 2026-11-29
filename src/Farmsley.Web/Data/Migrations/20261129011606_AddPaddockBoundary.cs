using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Farmsley.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPaddockBoundary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Boundary",
                table: "Paddocks",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Boundary",
                table: "Paddocks");
        }
    }
}
