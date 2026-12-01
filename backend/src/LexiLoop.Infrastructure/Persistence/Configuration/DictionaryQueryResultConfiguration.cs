using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryQueryResultConfiguration : IEntityTypeConfiguration<DictionaryQueryResult>
{
    public void Configure(EntityTypeBuilder<DictionaryQueryResult> builder)
    {
        builder.ToTable("dictionary_query_results", table =>
        {
            table.HasCheckConstraint("CK_dqr_bounds", "ordinal BETWEEN 1 AND 4096 AND visible_revision > 0");
        });
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever().IsRequired();
        builder.Property(item => item.OperationId).HasColumnName("operation_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.Ordinal).HasColumnName("ordinal").HasColumnType("integer").IsRequired();
        builder.Property(item => item.VisibleRevision).HasColumnName("visible_revision").HasColumnType("bigint").IsRequired();
        builder.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(item => new { item.OperationId, item.WordLexemeId }).IsUnique().HasDatabaseName("UX_dqr_owner");
        builder.HasIndex(item => new { item.OperationId, item.Ordinal }).IsUnique().HasDatabaseName("UX_dqr_ordinal");
        builder.HasIndex(item => new { item.OperationId, item.VisibleRevision, item.Ordinal }).HasDatabaseName("IX_dqr_watermark");

        builder.HasOne<DictionaryQueryOperation>().WithMany().HasForeignKey(item => item.OperationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_results_1");
        builder.HasOne<WordLexeme>().WithMany().HasForeignKey(item => item.WordLexemeId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_results_2");
    }
}
