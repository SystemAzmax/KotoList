using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KotoList.Data.Local.Migrations
{
    /// <inheritdoc />
    public partial class AddStaysInPlace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "StaysInPlace",
                table: "TaskItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StaysInPlace",
                table: "TaskItems");
        }
    }
}
