using System;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentEmbeddings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DocumentChunks_OrganizationId_DocumentId_ChunkingId",
                schema: "knowledge",
                table: "DocumentChunks");

            migrationBuilder.AddColumn<string>(
                name: "DocumentTitle",
                schema: "knowledge",
                table: "DocumentChunkings",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE chunking SET DocumentTitle = document.Name
                FROM knowledge.DocumentChunkings AS chunking
                INNER JOIN knowledge.Documents AS document
                  ON document.OrganizationId = chunking.OrganizationId AND document.Id = chunking.DocumentId;
                """);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_DocumentChunks_OrganizationId_DocumentId_ChunkingId_Id",
                schema: "knowledge",
                table: "DocumentChunks",
                columns: new[] { "OrganizationId", "DocumentId", "ChunkingId", "Id" });

            migrationBuilder.CreateTable(
                name: "EmbeddingDeploymentWindows",
                schema: "knowledge",
                columns: table => new
                {
                    DeploymentKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    WindowStartUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Requests = table.Column<int>(type: "int", nullable: false),
                    Tokens = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmbeddingDeploymentWindows", x => new { x.DeploymentKey, x.WindowStartUtc });
                });

            migrationBuilder.CreateTable(
                name: "EmbeddingProfiles",
                schema: "knowledge",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ModelVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Dimensions = table.Column<int>(type: "int", nullable: false),
                    InputFormatVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmbeddingProfiles", x => x.Id);
                    table.CheckConstraint("CK_EmbeddingProfiles_Dimensions", "[Dimensions] = 1536");
                });

            migrationBuilder.CreateTable(
                name: "DocumentChunkEmbeddings",
                schema: "knowledge",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChunkSetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentChunkId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmbeddingProfileId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    InputHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Vector = table.Column<SqlVector<float>>(type: "vector(1536)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentChunkEmbeddings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentChunkEmbeddings_DocumentChunks_OrganizationId_DocumentId_ChunkSetId_DocumentChunkId",
                        columns: x => new { x.OrganizationId, x.DocumentId, x.ChunkSetId, x.DocumentChunkId },
                        principalSchema: "knowledge",
                        principalTable: "DocumentChunks",
                        principalColumns: new[] { "OrganizationId", "DocumentId", "ChunkingId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DocumentChunkEmbeddings_EmbeddingProfiles_EmbeddingProfileId",
                        column: x => x.EmbeddingProfileId,
                        principalSchema: "knowledge",
                        principalTable: "EmbeddingProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentEmbeddingCompletions",
                schema: "knowledge",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChunkSetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmbeddingProfileId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentEmbeddingCompletions", x => new { x.OrganizationId, x.ChunkSetId, x.EmbeddingProfileId });
                    table.ForeignKey(
                        name: "FK_DocumentEmbeddingCompletions_DocumentChunkings_OrganizationId_DocumentId_ChunkSetId",
                        columns: x => new { x.OrganizationId, x.DocumentId, x.ChunkSetId },
                        principalSchema: "knowledge",
                        principalTable: "DocumentChunkings",
                        principalColumns: new[] { "OrganizationId", "DocumentId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DocumentEmbeddingCompletions_EmbeddingProfiles_EmbeddingProfileId",
                        column: x => x.EmbeddingProfileId,
                        principalSchema: "knowledge",
                        principalTable: "EmbeddingProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentEmbeddingJobs",
                schema: "knowledge",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChunkSetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmbeddingProfileId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LeaseOwner = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentEmbeddingJobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentEmbeddingJobs_DocumentChunkings_OrganizationId_DocumentId_ChunkSetId",
                        columns: x => new { x.OrganizationId, x.DocumentId, x.ChunkSetId },
                        principalSchema: "knowledge",
                        principalTable: "DocumentChunkings",
                        principalColumns: new[] { "OrganizationId", "DocumentId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DocumentEmbeddingJobs_EmbeddingProfiles_EmbeddingProfileId",
                        column: x => x.EmbeddingProfileId,
                        principalSchema: "knowledge",
                        principalTable: "EmbeddingProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunkEmbeddings_EmbeddingProfileId",
                schema: "knowledge",
                table: "DocumentChunkEmbeddings",
                column: "EmbeddingProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunkEmbeddings_OrganizationId_ChunkSetId_EmbeddingProfileId_DocumentChunkId",
                schema: "knowledge",
                table: "DocumentChunkEmbeddings",
                columns: new[] { "OrganizationId", "ChunkSetId", "EmbeddingProfileId", "DocumentChunkId" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunkEmbeddings_OrganizationId_DocumentChunkId_EmbeddingProfileId",
                schema: "knowledge",
                table: "DocumentChunkEmbeddings",
                columns: new[] { "OrganizationId", "DocumentChunkId", "EmbeddingProfileId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunkEmbeddings_OrganizationId_DocumentId_ChunkSetId_DocumentChunkId",
                schema: "knowledge",
                table: "DocumentChunkEmbeddings",
                columns: new[] { "OrganizationId", "DocumentId", "ChunkSetId", "DocumentChunkId" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentEmbeddingCompletions_EmbeddingProfileId",
                schema: "knowledge",
                table: "DocumentEmbeddingCompletions",
                column: "EmbeddingProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentEmbeddingCompletions_OrganizationId_DocumentId_ChunkSetId",
                schema: "knowledge",
                table: "DocumentEmbeddingCompletions",
                columns: new[] { "OrganizationId", "DocumentId", "ChunkSetId" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentEmbeddingJobs_EmbeddingProfileId",
                schema: "knowledge",
                table: "DocumentEmbeddingJobs",
                column: "EmbeddingProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentEmbeddingJobs_OrganizationId_ChunkSetId_EmbeddingProfileId",
                schema: "knowledge",
                table: "DocumentEmbeddingJobs",
                columns: new[] { "OrganizationId", "ChunkSetId", "EmbeddingProfileId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentEmbeddingJobs_OrganizationId_DocumentId_ChunkSetId",
                schema: "knowledge",
                table: "DocumentEmbeddingJobs",
                columns: new[] { "OrganizationId", "DocumentId", "ChunkSetId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmbeddingJobs_Cleanup",
                schema: "knowledge",
                table: "DocumentEmbeddingJobs",
                columns: new[] { "CompletedAtUtc", "Id" },
                filter: "[Status] = 'Completed'");

            migrationBuilder.CreateIndex(
                name: "IX_EmbeddingJobs_Expired",
                schema: "knowledge",
                table: "DocumentEmbeddingJobs",
                columns: new[] { "EmbeddingProfileId", "LeaseExpiresAt", "Id" },
                filter: "[Status] = 'Processing'");

            migrationBuilder.CreateIndex(
                name: "IX_EmbeddingJobs_Runnable",
                schema: "knowledge",
                table: "DocumentEmbeddingJobs",
                columns: new[] { "EmbeddingProfileId", "NextAttemptAt", "Id" },
                filter: "[Status] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_EmbeddingDeploymentWindows_WindowStartUtc",
                schema: "knowledge",
                table: "EmbeddingDeploymentWindows",
                column: "WindowStartUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentChunkEmbeddings",
                schema: "knowledge");

            migrationBuilder.DropTable(
                name: "DocumentEmbeddingCompletions",
                schema: "knowledge");

            migrationBuilder.DropTable(
                name: "DocumentEmbeddingJobs",
                schema: "knowledge");

            migrationBuilder.DropTable(
                name: "EmbeddingDeploymentWindows",
                schema: "knowledge");

            migrationBuilder.DropTable(
                name: "EmbeddingProfiles",
                schema: "knowledge");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_DocumentChunks_OrganizationId_DocumentId_ChunkingId_Id",
                schema: "knowledge",
                table: "DocumentChunks");

            migrationBuilder.DropColumn(
                name: "DocumentTitle",
                schema: "knowledge",
                table: "DocumentChunkings");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunks_OrganizationId_DocumentId_ChunkingId",
                schema: "knowledge",
                table: "DocumentChunks",
                columns: new[] { "OrganizationId", "DocumentId", "ChunkingId" });
        }
    }
}
