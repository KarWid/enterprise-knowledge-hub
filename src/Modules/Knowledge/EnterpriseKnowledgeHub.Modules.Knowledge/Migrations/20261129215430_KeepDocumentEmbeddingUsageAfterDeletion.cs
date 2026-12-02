using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Migrations
{
    /// <inheritdoc />
    public partial class KeepDocumentEmbeddingUsageAfterDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DocumentEmbeddingUsage_Documents_OrganizationId_DocumentId",
                schema: "knowledge",
                table: "DocumentEmbeddingUsage");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_DocumentEmbeddingUsage_Documents_OrganizationId_DocumentId",
                schema: "knowledge",
                table: "DocumentEmbeddingUsage",
                columns: new[] { "OrganizationId", "DocumentId" },
                principalSchema: "knowledge",
                principalTable: "Documents",
                principalColumns: new[] { "OrganizationId", "Id" },
                onDelete: ReferentialAction.Cascade);
        }
    }
}
