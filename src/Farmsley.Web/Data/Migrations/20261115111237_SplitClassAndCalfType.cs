using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Farmsley.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class SplitClassAndCalfType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Sex",
                table: "Animals",
                newName: "Class");

            migrationBuilder.AddColumn<string>(
                name: "CalfType",
                table: "Animals",
                type: "TEXT",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CalfType",
                table: "Animals");

            migrationBuilder.RenameColumn(
                name: "Class",
                table: "Animals",
                newName: "Sex");
        }
    }
}
