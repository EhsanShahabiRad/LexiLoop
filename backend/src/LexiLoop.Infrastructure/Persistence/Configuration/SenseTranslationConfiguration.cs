using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class SenseTranslationConfiguration : IEntityTypeConfiguration<SenseTranslation>
{
    public void Configure(EntityTypeBuilder<SenseTranslation> builder)
    {
        builder.ToTable("sense_translations", table=>table.HasCheckConstraint("CK_sense_translations_reference_definition",
            "((reference_definition_text IS NULL AND reference_definition_source_id IS NULL) OR (reference_definition_text IS NOT NULL AND reference_definition_source_id IS NOT NULL AND reference_definition_text = btrim(reference_definition_text) AND char_length(reference_definition_text) BETWEEN 1 AND 512))"));
        builder.Property(t=>t.ReferenceDefinitionText).HasColumnName("reference_definition_text").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(t=>t.ReferenceDefinitionSourceId).HasColumnName("reference_definition_source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.HasIndex(t=>t.ReferenceDefinitionSourceId).HasDatabaseName("IX_sense_translations_reference_definition_source_id");
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(t=>t.ReferenceDefinitionSourceId).HasConstraintName("FK_sense_translations_reference_definition_source").OnDelete(DeleteBehavior.Restrict);
        builder.HasKey(translation => translation.Id);

        builder.Property(translation => translation.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(translation => translation.SenseId).HasColumnName("sense_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(translation => translation.TargetLanguageId).HasColumnName("target_language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(translation => translation.TargetWordId).HasColumnName("target_word_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(translation => translation.TargetWordLexemeId).HasColumnName("target_word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(translation => translation.TranslationText).HasColumnName("translation_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(translation => translation.NormalizedTranslationText).HasColumnName("normalized_translation_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(translation => translation.SearchTranslationText).HasColumnName("search_translation_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(translation => translation.UsageNote).HasColumnName("usage_note").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(translation => translation.RegisterLabel).HasColumnName("register_label").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(translation => translation.FeaturesJson).HasColumnName("features_json").HasColumnType(EntityConfigurationConstants.Jsonb);
        builder.Property(translation => translation.DisplayOrder).HasColumnName("display_order").IsRequired();
        builder.Property(translation => translation.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(translation => translation.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(translation => translation.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(translation => new { translation.SenseId, translation.TargetLanguageId, translation.NormalizedTranslationText }).IsUnique();
        builder.HasIndex(translation => new { translation.TargetLanguageId, translation.SearchTranslationText });
        builder.HasIndex(translation => translation.TargetWordId);
        builder.HasIndex(translation => translation.TargetWordLexemeId);

        builder.HasOne(translation => translation.Sense).WithMany(sense => sense.Translations).HasForeignKey(translation => translation.SenseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Language>().WithMany().HasForeignKey(translation => translation.TargetLanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Word>().WithMany().HasForeignKey(translation => translation.TargetWordId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<WordLexeme>().WithMany().HasForeignKey(translation => translation.TargetWordLexemeId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(translation => translation.SourceId).OnDelete(DeleteBehavior.SetNull);
    }
}
