using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuattroLingo.Migrations
{
    /// <inheritdoc />
    public partial class DeleteSetsWithTheirFolder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sets_SetFolders_FolderId",
                table: "Sets");

            // Sets without a folder are invisible in the app. Their cards go with them through the existing cascade.
            migrationBuilder.Sql("""DELETE FROM "Sets" WHERE "FolderId" IS NULL;""");

            migrationBuilder.AlterColumn<int>(
                name: "FolderId",
                table: "Sets",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Sets_SetFolders_FolderId",
                table: "Sets",
                column: "FolderId",
                principalTable: "SetFolders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sets_SetFolders_FolderId",
                table: "Sets");

            migrationBuilder.AlterColumn<int>(
                name: "FolderId",
                table: "Sets",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddForeignKey(
                name: "FK_Sets_SetFolders_FolderId",
                table: "Sets",
                column: "FolderId",
                principalTable: "SetFolders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
