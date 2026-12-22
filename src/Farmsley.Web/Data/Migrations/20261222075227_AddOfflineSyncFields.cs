using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Farmsley.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOfflineSyncFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OfflineId",
                table: "Movements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecordedAt",
                table: "Movements",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // Moves made before this have no recorded time: use midnight on the day of the move, so they still sort by date.
            migrationBuilder.Sql("UPDATE Movements SET RecordedAt = Date || ' 00:00:00';");

            migrationBuilder.AddColumn<Guid>(
                name: "OfflineId",
                table: "HealthRecords",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OfflineId",
                table: "Animals",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Movements_OfflineId",
                table: "Movements",
                column: "OfflineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HealthRecords_OfflineId",
                table: "HealthRecords",
                column: "OfflineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Animals_OfflineId",
                table: "Animals",
                column: "OfflineId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Movements_OfflineId",
                table: "Movements");

            migrationBuilder.DropIndex(
                name: "IX_HealthRecords_OfflineId",
                table: "HealthRecords");

            migrationBuilder.DropIndex(
                name: "IX_Animals_OfflineId",
                table: "Animals");

            migrationBuilder.DropColumn(
                name: "OfflineId",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "OfflineId",
                table: "HealthRecords");

            migrationBuilder.DropColumn(
                name: "OfflineId",
                table: "Animals");
        }
    }
}
