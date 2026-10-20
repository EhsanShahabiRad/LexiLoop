using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class PronunciationConfiguration : IEntityTypeConfiguration<Pronunciation>
{
    public void Configure(EntityTypeBuilder<Pronunciation> builder)
    {
        builder.ToTable("pronunciations");
        builder.HasKey(pronunciation => pronunciation.Id);

        builder.Property(pronunciation => pronunciation.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(pronunciation => pronunciation.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(pronunciation => pronunciation.WordFormId).HasColumnName("word_form_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(pronunciation => pronunciation.LanguageId).HasColumnName("language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(pronunciation => pronunciation.Text).HasColumnName("text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(pronunciation => pronunciation.NormalizedText).HasColumnName("normalized_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(pronunciation => pronunciation.Ipa).HasColumnName("ipa").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(pronunciation => pronunciation.Accent).HasColumnName("accent").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(pronunciation => pronunciation.Region).HasColumnName("region").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(pronunciation => pronunciation.AudioUrl).HasColumnName("audio_url").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(pronunciation => pronunciation.AudioFormat).HasColumnName("audio_format").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(pronunciation => pronunciation.FeaturesJson).HasColumnName("features_json").HasColumnType(EntityConfigurationConstants.Jsonb);
        builder.Property(pronunciation => pronunciation.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(pronunciation => pronunciation.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(pronunciation => pronunciation.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(pronunciation => new { pronunciation.WordLexemeId, pronunciation.NormalizedText, pronunciation.Ipa });
        builder.HasIndex(pronunciation => pronunciation.WordFormId);
        builder.HasIndex(pronunciation => new { pronunciation.LanguageId, pronunciation.NormalizedText });

        builder.HasOne(pronunciation => pronunciation.WordLexeme).WithMany(lexeme => lexeme.Pronunciations).HasForeignKey(pronunciation => pronunciation.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WordForm>().WithMany().HasForeignKey(pronunciation => pronunciation.WordFormId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Language>().WithMany().HasForeignKey(pronunciation => pronunciation.LanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(pronunciation => pronunciation.SourceId).OnDelete(DeleteBehavior.SetNull);
    }
}
