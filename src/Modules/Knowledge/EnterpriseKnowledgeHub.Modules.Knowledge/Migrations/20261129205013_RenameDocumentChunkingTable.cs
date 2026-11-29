using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Migrations
{
    /// <inheritdoc />
    public partial class RenameDocumentChunkingTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            Rename(migrationBuilder, "DocumentChunkings", "DocumentChunkingJobs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            Rename(migrationBuilder, "DocumentChunkingJobs", "DocumentChunkings");
        }

        private static void Rename(MigrationBuilder migrationBuilder, string oldTable, string newTable)
        {
            const string schema = "knowledge";

            migrationBuilder.RenameTable(name: oldTable, schema: schema, newName: newTable, newSchema: schema);

            string[] indexes =
            [
                $"IX_{oldTable}_ExtractionId_ConfigurationKey",
                $"IX_{oldTable}_OrganizationId_DocumentId_ExtractionId",
                $"IX_{oldTable}_Status_NextAttemptAt_LeaseExpiresAt"
            ];

            foreach (var index in indexes)
            {
                migrationBuilder.RenameIndex(
                    name: index,
                    schema: schema,
                    table: newTable,
                    newName: index.Replace(oldTable, newTable, StringComparison.Ordinal));
            }

            // Renaming the primary and alternate key constraints also renames their backing indexes.
            string[] constraints =
            [
                $"PK_{oldTable}",
                $"AK_{oldTable}_OrganizationId_DocumentId_Id",
                $"FK_{oldTable}_DocumentTextExtractions_OrganizationId_DocumentId_ExtractionId",
                $"FK_DocumentChunks_{oldTable}_OrganizationId_DocumentId_ChunkingId",
                $"FK_DocumentEmbeddingJobs_{oldTable}_OrganizationId_DocumentId_ChunkSetId",
                $"FK_DocumentEmbeddingCompletions_{oldTable}_OrganizationId_DocumentId_ChunkSetId"
            ];

            foreach (var constraint in constraints)
            {
                var newName = constraint.Replace(oldTable, newTable, StringComparison.Ordinal);
                migrationBuilder.Sql($"EXEC sys.sp_rename N'[{schema}].[{constraint}]', N'{newName}', N'OBJECT';");
            }
        }
    }
}
