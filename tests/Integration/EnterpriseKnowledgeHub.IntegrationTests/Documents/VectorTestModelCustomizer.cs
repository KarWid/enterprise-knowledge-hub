using System.Runtime.InteropServices;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace EnterpriseKnowledgeHub.IntegrationTests.Documents;

// SQLite uses a binary column for the test vectors. Native vector behavior is covered by EmbeddingSqlServerTests.
internal sealed class VectorTestModelCustomizer(ModelCustomizerDependencies dependencies)
    : RelationalModelCustomizer(dependencies)
{
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);

        modelBuilder.Entity<DocumentChunkEmbedding>()
            .Property(embedding => embedding.Vector)
            .HasConversion(vector => Encode(vector), bytes => Decode(bytes))
            .HasColumnType("BLOB");
    }

    private static byte[] Encode(SqlVector<float> vector)
    {
        return MemoryMarshal.AsBytes(vector.Memory.Span).ToArray();
    }

    private static SqlVector<float> Decode(byte[] bytes)
    {
        var values = MemoryMarshal.Cast<byte, float>(bytes).ToArray();
        return new SqlVector<float>(values);
    }
}
