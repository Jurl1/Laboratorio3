using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lab3.Web.Migrations
{
    /// <inheritdoc />
    public partial class FavoritosTitulos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CollectionId",
                table: "Titles",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CollectionName",
                table: "Titles",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FavoriteTitles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "varchar(255)", nullable: false),
                    TitleId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FavoriteTitles", x => new { x.UserId, x.TitleId });
                    table.ForeignKey(
                        name: "FK_FavoriteTitles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FavoriteTitles_Titles_TitleId",
                        column: x => x.TitleId,
                        principalTable: "Titles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Titles_CollectionId",
                table: "Titles",
                column: "CollectionId");

            migrationBuilder.CreateIndex(
                name: "IX_FavoriteTitles_TitleId",
                table: "FavoriteTitles",
                column: "TitleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FavoriteTitles");

            migrationBuilder.DropIndex(
                name: "IX_Titles_CollectionId",
                table: "Titles");

            migrationBuilder.DropColumn(
                name: "CollectionId",
                table: "Titles");

            migrationBuilder.DropColumn(
                name: "CollectionName",
                table: "Titles");
        }
    }
}
