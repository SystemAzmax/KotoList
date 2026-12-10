using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KotoList.Data.Local.Migrations
{
    /// <inheritdoc />
    public partial class AddListSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "TaskLists",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceId",
                table: "TaskLists",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskLists_Source_SourceId",
                table: "TaskLists",
                columns: new[] { "Source", "SourceId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TaskLists_Source_SourceId",
                table: "TaskLists");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "TaskLists");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "TaskLists");
        }
    }
}
