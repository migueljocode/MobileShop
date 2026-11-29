using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MobileShop.Dal.Migrations
{
    /// <inheritdoc />
    public partial class MoveConnectorsToLookupTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Guards (every table, first)
            migrationBuilder.Sql("""
                CREATE TEMP TABLE "__connector_guard" (
                    "legacy_ok" INTEGER NOT NULL CONSTRAINT "abort_unmapped_legacy_connector_value" CHECK ("legacy_ok" = 1),
                    "seed_ok" INTEGER NOT NULL CONSTRAINT "abort_connector_seed_rows_missing" CHECK ("seed_ok" = 1)
                );
                INSERT INTO "__connector_guard" ("legacy_ok", "seed_ok")
                SELECT CASE WHEN EXISTS (SELECT 1 FROM "Headphones"
                                         WHERE "Connector" IS NOT NULL AND (typeof("Connector") <> 'integer' OR "Connector" NOT BETWEEN 0 AND 8))
                       THEN 0 ELSE 1 END,
                       CASE WHEN (SELECT COUNT(*) FROM "Connectors" WHERE "Id" BETWEEN 1 AND 9) = 9 THEN 1 ELSE 0 END;
                DROP TABLE "__connector_guard";
                """);

            migrationBuilder.Sql("""
                CREATE TEMP TABLE "__connector_guard" (
                    "legacy_ok" INTEGER NOT NULL CONSTRAINT "abort_unmapped_legacy_connector_value" CHECK ("legacy_ok" = 1),
                    "seed_ok" INTEGER NOT NULL CONSTRAINT "abort_connector_seed_rows_missing" CHECK ("seed_ok" = 1)
                );
                INSERT INTO "__connector_guard" ("legacy_ok", "seed_ok")
                SELECT CASE WHEN EXISTS (SELECT 1 FROM "PowerBankPorts"
                                         WHERE typeof("Connector") <> 'integer' OR "Connector" NOT BETWEEN 0 AND 8)
                       THEN 0 ELSE 1 END,
                       CASE WHEN (SELECT COUNT(*) FROM "Connectors" WHERE "Id" BETWEEN 1 AND 9) = 9 THEN 1 ELSE 0 END;
                DROP TABLE "__connector_guard";
                """);

            // 2. Headphones
            migrationBuilder.AddColumn<int>(
                name: "ConnectorId",
                table: "Headphones",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "Headphones" SET "ConnectorId" = "Connector" + 1 WHERE "Connector" IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "Connector",
                table: "Headphones");

            migrationBuilder.CreateIndex(
                name: "IX_Headphones_ConnectorId",
                table: "Headphones",
                column: "ConnectorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Headphones_Connectors_ConnectorId",
                table: "Headphones",
                column: "ConnectorId",
                principalTable: "Connectors",
                principalColumn: "Id",
                onDelete: ReferentialAction.NoAction);

            // 3. PowerBankPorts
            migrationBuilder.AddColumn<int>(
                name: "ConnectorId",
                table: "PowerBankPorts",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "PowerBankPorts" SET "ConnectorId" = "Connector" + 1;
                """);

            migrationBuilder.AlterColumn<int>(
                name: "ConnectorId",
                table: "PowerBankPorts",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "Connector",
                table: "PowerBankPorts");

            migrationBuilder.CreateIndex(
                name: "IX_PowerBankPorts_ConnectorId",
                table: "PowerBankPorts",
                column: "ConnectorId");

            migrationBuilder.AddForeignKey(
                name: "FK_PowerBankPorts_Connectors_ConnectorId",
                table: "PowerBankPorts",
                column: "ConnectorId",
                principalTable: "Connectors",
                principalColumn: "Id",
                onDelete: ReferentialAction.NoAction);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 1. Guards (every table, first)
            migrationBuilder.Sql("""
                CREATE TEMP TABLE "__connector_guard" (
                    "ok" INTEGER NOT NULL CONSTRAINT "abort_connector_id_outside_legacy_enum_range" CHECK ("ok" = 1)
                );
                INSERT INTO "__connector_guard" ("ok")
                SELECT CASE WHEN EXISTS (SELECT 1 FROM "Headphones" WHERE "ConnectorId" IS NOT NULL AND "ConnectorId" NOT BETWEEN 1 AND 9)
                       THEN 0 ELSE 1 END;
                DROP TABLE "__connector_guard";
                """);

            migrationBuilder.Sql("""
                CREATE TEMP TABLE "__connector_guard" (
                    "ok" INTEGER NOT NULL CONSTRAINT "abort_connector_id_outside_legacy_enum_range" CHECK ("ok" = 1)
                );
                INSERT INTO "__connector_guard" ("ok")
                SELECT CASE WHEN EXISTS (SELECT 1 FROM "PowerBankPorts" WHERE "ConnectorId" NOT BETWEEN 1 AND 9)
                       THEN 0 ELSE 1 END;
                DROP TABLE "__connector_guard";
                """);

            // 2. Headphones
            migrationBuilder.DropForeignKey(
                name: "FK_Headphones_Connectors_ConnectorId",
                table: "Headphones");

            migrationBuilder.DropIndex(
                name: "IX_Headphones_ConnectorId",
                table: "Headphones");

            migrationBuilder.AddColumn<int>(
                name: "Connector",
                table: "Headphones",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "Headphones" SET "Connector" = "ConnectorId" - 1 WHERE "ConnectorId" IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "ConnectorId",
                table: "Headphones");

            // 3. PowerBankPorts
            migrationBuilder.DropForeignKey(
                name: "FK_PowerBankPorts_Connectors_ConnectorId",
                table: "PowerBankPorts");

            migrationBuilder.DropIndex(
                name: "IX_PowerBankPorts_ConnectorId",
                table: "PowerBankPorts");

            migrationBuilder.AddColumn<int>(
                name: "Connector",
                table: "PowerBankPorts",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("""
                UPDATE "PowerBankPorts" SET "Connector" = "ConnectorId" - 1;
                """);

            migrationBuilder.DropColumn(
                name: "ConnectorId",
                table: "PowerBankPorts");
        }
    }
}
