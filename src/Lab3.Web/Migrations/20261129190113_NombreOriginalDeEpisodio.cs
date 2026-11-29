using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lab3.Web.Migrations
{
    /// <inheritdoc />
    public partial class NombreOriginalDeEpisodio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OriginalName",
                table: "Episodes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OriginalName",
                table: "Episodes");
        }
    }
}
