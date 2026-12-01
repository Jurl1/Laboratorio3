using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace Lab3.Web.Migrations
{
    /// <inheritdoc />
    public partial class Novedades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RelatedReleases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TitleId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<int>(type: "int", nullable: false),
                    CollectionId = table.Column<int>(type: "int", nullable: true),
                    CollectionName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    PersonId = table.Column<int>(type: "int", nullable: true),
                    Character = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    DetectedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RelatedReleases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RelatedReleases_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RelatedReleases_Titles_TitleId",
                        column: x => x.TitleId,
                        principalTable: "Titles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_RelatedReleases_CollectionId",
                table: "RelatedReleases",
                column: "CollectionId");

            migrationBuilder.CreateIndex(
                name: "IX_RelatedReleases_DetectedAt",
                table: "RelatedReleases",
                column: "DetectedAt");

            migrationBuilder.CreateIndex(
                name: "IX_RelatedReleases_PersonId",
                table: "RelatedReleases",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_RelatedReleases_TitleId_CollectionId",
                table: "RelatedReleases",
                columns: new[] { "TitleId", "CollectionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RelatedReleases_TitleId_PersonId",
                table: "RelatedReleases",
                columns: new[] { "TitleId", "PersonId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RelatedReleases");
        }
    }
}
