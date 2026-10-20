using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class LexicalRelationConfiguration : IEntityTypeConfiguration<LexicalRelation>
{
    public void Configure(EntityTypeBuilder<LexicalRelation> builder)
    {
        builder.ToTable("lexical_relations");
        builder.HasKey(relation => relation.Id);

        builder.Property(relation => relation.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(relation => relation.SourceWordLexemeId).HasColumnName("source_word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(relation => relation.SourceSenseId).HasColumnName("source_sense_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(relation => relation.RelationType).HasColumnName("relation_type").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(relation => relation.TargetLanguageId).HasColumnName("target_language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(relation => relation.TargetText).HasColumnName("target_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(relation => relation.NormalizedTargetText).HasColumnName("normalized_target_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(relation => relation.TargetSearchText).HasColumnName("target_search_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(relation => relation.TargetWordId).HasColumnName("target_word_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(relation => relation.TargetWordLexemeId).HasColumnName("target_word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(relation => relation.TargetSenseId).HasColumnName("target_sense_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(relation => relation.ResolutionStatus).HasColumnName("resolution_status").HasColumnType(EntityConfigurationConstants.Text).HasConversion(EnumConversions.LexicalRelationResolutionStatusConverter).IsRequired();
        builder.Property(relation => relation.FeaturesJson).HasColumnName("features_json").HasColumnType(EntityConfigurationConstants.Jsonb);
        builder.Property(relation => relation.DisplayOrder).HasColumnName("display_order").IsRequired();
        builder.Property(relation => relation.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(relation => relation.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(relation => relation.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(relation => new { relation.SourceWordLexemeId, relation.RelationType });
        builder.HasIndex(relation => new { relation.SourceSenseId, relation.RelationType });
        builder.HasIndex(relation => new { relation.TargetLanguageId, relation.TargetSearchText });
        builder.HasIndex(relation => relation.TargetWordId);
        builder.HasIndex(relation => relation.TargetWordLexemeId);
        builder.HasIndex(relation => relation.ResolutionStatus);

        builder.HasOne(relation => relation.SourceWordLexeme).WithMany(lexeme => lexeme.LexicalRelations).HasForeignKey(relation => relation.SourceWordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WordSense>().WithMany().HasForeignKey(relation => relation.SourceSenseId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Language>().WithMany().HasForeignKey(relation => relation.TargetLanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Word>().WithMany().HasForeignKey(relation => relation.TargetWordId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<WordLexeme>().WithMany().HasForeignKey(relation => relation.TargetWordLexemeId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<WordSense>().WithMany().HasForeignKey(relation => relation.TargetSenseId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(relation => relation.SourceId).OnDelete(DeleteBehavior.SetNull);
    }
}
