using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentEmbeddingUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DocumentEmbeddingUsage",
                schema: "knowledge",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmbeddingProfileId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    InputTokens = table.Column<long>(type: "bigint", nullable: true),
                    ProviderRequestId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentEmbeddingUsage", x => x.RequestId);
                    table.ForeignKey(
                        name: "FK_DocumentEmbeddingUsage_Documents_OrganizationId_DocumentId",
                        columns: x => new { x.OrganizationId, x.DocumentId },
                        principalSchema: "knowledge",
                        principalTable: "Documents",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentEmbeddingUsage_OrganizationId_DocumentId_RecordedAtUtc",
                schema: "knowledge",
                table: "DocumentEmbeddingUsage",
                columns: new[] { "OrganizationId", "DocumentId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentEmbeddingUsage_RecordedAtUtc_RequestId",
                schema: "knowledge",
                table: "DocumentEmbeddingUsage",
                columns: new[] { "RecordedAtUtc", "RequestId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentEmbeddingUsage",
                schema: "knowledge");
        }
    }
}
