using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class ExampleSentenceConfiguration : IEntityTypeConfiguration<ExampleSentence>
{
    public void Configure(EntityTypeBuilder<ExampleSentence> builder)
    {
        builder.ToTable("example_sentences");
        builder.HasKey(example => example.Id);

        builder.Property(example => example.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(example => example.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(example => example.SenseId).HasColumnName("sense_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(example => example.SenseTranslationId).HasColumnName("sense_translation_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(example => example.SourceLanguageId).HasColumnName("source_language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(example => example.SourceSentence).HasColumnName("source_sentence").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(example => example.NormalizedSourceSentence).HasColumnName("normalized_source_sentence").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(example => example.TargetLanguageId).HasColumnName("target_language_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(example => example.TranslatedSentence).HasColumnName("translated_sentence").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(example => example.NormalizedTranslatedSentence).HasColumnName("normalized_translated_sentence").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(example => example.DifficultyLevel).HasColumnName("difficulty_level").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(example => example.Note).HasColumnName("note").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(example => example.FeaturesJson).HasColumnName("features_json").HasColumnType(EntityConfigurationConstants.Jsonb);
        builder.Property(example => example.DisplayOrder).HasColumnName("display_order").IsRequired();
        builder.Property(example => example.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(example => example.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(example => example.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(example => new { example.WordLexemeId, example.DisplayOrder });
        builder.HasIndex(example => new { example.SenseId, example.NormalizedSourceSentence, example.TargetLanguageId });
        builder.HasIndex(example => example.SenseTranslationId);

        builder.HasOne(example => example.WordLexeme).WithMany(lexeme => lexeme.ExampleSentences).HasForeignKey(example => example.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WordSense>().WithMany().HasForeignKey(example => example.SenseId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<SenseTranslation>().WithMany().HasForeignKey(example => example.SenseTranslationId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Language>().WithMany().HasForeignKey(example => example.SourceLanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Language>().WithMany().HasForeignKey(example => example.TargetLanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(example => example.SourceId).OnDelete(DeleteBehavior.SetNull);
    }
}
