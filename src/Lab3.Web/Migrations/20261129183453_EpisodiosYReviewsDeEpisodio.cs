using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Lab3.Web.Migrations
{
    /// <inheritdoc />
    public partial class EpisodiosYReviewsDeEpisodio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Reviews_UserId_TitleId",
                table: "Reviews");

            migrationBuilder.AddColumn<int>(
                name: "EpisodeId",
                table: "Reviews",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Episodes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TitleId = table.Column<int>(type: "integer", nullable: false),
                    SeasonNumber = table.Column<int>(type: "integer", nullable: false),
                    EpisodeNumber = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    AirDate = table.Column<DateOnly>(type: "date", nullable: true),
                    StillPath = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LastSyncedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Episodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Episodes_Titles_TitleId",
                        column: x => x.TitleId,
                        principalTable: "Titles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_EpisodeId",
                table: "Reviews",
                column: "EpisodeId");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_UserId_EpisodeId",
                table: "Reviews",
                columns: new[] { "UserId", "EpisodeId" },
                unique: true,
                filter: "\"EpisodeId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_UserId_TitleId",
                table: "Reviews",
                columns: new[] { "UserId", "TitleId" },
                unique: true,
                filter: "\"EpisodeId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Episodes_TitleId_SeasonNumber_EpisodeNumber",
                table: "Episodes",
                columns: new[] { "TitleId", "SeasonNumber", "EpisodeNumber" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Reviews_Episodes_EpisodeId",
                table: "Reviews",
                column: "EpisodeId",
                principalTable: "Episodes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reviews_Episodes_EpisodeId",
                table: "Reviews");

            migrationBuilder.DropTable(
                name: "Episodes");

            migrationBuilder.DropIndex(
                name: "IX_Reviews_EpisodeId",
                table: "Reviews");

            migrationBuilder.DropIndex(
                name: "IX_Reviews_UserId_EpisodeId",
                table: "Reviews");

            migrationBuilder.DropIndex(
                name: "IX_Reviews_UserId_TitleId",
                table: "Reviews");

            migrationBuilder.DropColumn(
                name: "EpisodeId",
                table: "Reviews");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_UserId_TitleId",
                table: "Reviews",
                columns: new[] { "UserId", "TitleId" },
                unique: true);
        }
    }
}
