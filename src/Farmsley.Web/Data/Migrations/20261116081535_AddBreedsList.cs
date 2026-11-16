using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Farmsley.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBreedsList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Breeds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Breeds", x => x.Id);
                });

            migrationBuilder.AddColumn<int>(
                name: "BreedId",
                table: "Animals",
                type: "INTEGER",
                nullable: true);

            // Carry over breeds already typed into animals before the free-text column goes.
            // Names differing only by case or surrounding spaces become one breed.
            migrationBuilder.Sql("""
                INSERT INTO Breeds (Name)
                SELECT MIN(TRIM(Breed)) FROM Animals
                WHERE TRIM(COALESCE(Breed, '')) <> ''
                GROUP BY LOWER(TRIM(Breed));

                UPDATE Animals
                SET BreedId = (SELECT b.Id FROM Breeds b WHERE LOWER(b.Name) = LOWER(TRIM(Animals.Breed)))
                WHERE TRIM(COALESCE(Breed, '')) <> '';
                """);

            migrationBuilder.DropColumn(
                name: "Breed",
                table: "Animals");

            migrationBuilder.CreateIndex(
                name: "IX_Animals_BreedId",
                table: "Animals",
                column: "BreedId");

            migrationBuilder.CreateIndex(
                name: "IX_Breeds_Name",
                table: "Breeds",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Animals_Breeds_BreedId",
                table: "Animals",
                column: "BreedId",
                principalTable: "Breeds",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Animals_Breeds_BreedId",
                table: "Animals");

            migrationBuilder.DropTable(
                name: "Breeds");

            migrationBuilder.DropIndex(
                name: "IX_Animals_BreedId",
                table: "Animals");

            migrationBuilder.DropColumn(
                name: "BreedId",
                table: "Animals");

            migrationBuilder.AddColumn<string>(
                name: "Breed",
                table: "Animals",
                type: "TEXT",
                maxLength: 100,
                nullable: true);
        }
    }
}
