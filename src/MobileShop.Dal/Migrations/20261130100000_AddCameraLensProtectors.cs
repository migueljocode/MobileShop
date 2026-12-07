using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MobileShop.Dal.Migrations
{
    /// <inheritdoc />
    public partial class AddCameraLensProtectors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CameraLensProtectors",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    TimeStamp = table.Column<byte[]>(type: "BLOB", rowVersion: true, nullable: true),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CameraLensProtectors", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CameraLensProtectors_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CameraLensProtectorModelFits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CameraLensProtectorId = table.Column<int>(type: "INTEGER", nullable: false),
                    ModelId = table.Column<int>(type: "INTEGER", nullable: false),
                    TimeStamp = table.Column<byte[]>(type: "BLOB", rowVersion: true, nullable: true),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CameraLensProtectorModelFits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CameraLensProtectorModelFits_CameraLensProtectors_CameraLensProtectorId",
                        column: x => x.CameraLensProtectorId,
                        principalTable: "CameraLensProtectors",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CameraLensProtectorModelFits_Models_ModelId",
                        column: x => x.ModelId,
                        principalTable: "Models",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CameraLensProtectors_ProductId",
                table: "CameraLensProtectors",
                column: "ProductId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CameraLensProtectorModelFits_CameraLensProtectorId_ModelId",
                table: "CameraLensProtectorModelFits",
                columns: new[] { "CameraLensProtectorId", "ModelId" },
                unique: true,
                filter: "IsDeleted = 0");

            migrationBuilder.CreateIndex(
                name: "IX_CameraLensProtectorModelFits_ModelId",
                table: "CameraLensProtectorModelFits",
                column: "ModelId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CameraLensProtectorModelFits");

            migrationBuilder.DropTable(
                name: "CameraLensProtectors");
        }
    }
}
