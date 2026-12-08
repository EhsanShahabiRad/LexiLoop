using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordSenseConfiguration : IEntityTypeConfiguration<WordSense>
{
    public void Configure(EntityTypeBuilder<WordSense> builder)
    {
        builder.ToTable("word_senses");
        builder.HasKey(sense => sense.Id);

        builder.Property(sense => sense.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(sense => sense.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(sense => sense.DefinitionLanguageId).HasColumnName("definition_language_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(sense => sense.DefinitionText).HasColumnName("definition_text").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(sense => sense.NormalizedDefinitionText).HasColumnName("normalized_definition_text").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(sense => sense.UsageNote).HasColumnName("usage_note").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(sense => sense.RegisterLabel).HasColumnName("register_label").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(sense => sense.DomainLabel).HasColumnName("domain_label").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(sense => sense.SenseKey).HasColumnName("sense_key").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(sense => sense.FeaturesJson).HasColumnName("features_json").HasColumnType(EntityConfigurationConstants.Jsonb);
        builder.Property(sense => sense.DisplayOrder).HasColumnName("display_order").IsRequired();
        builder.Property(sense => sense.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(sense => sense.SourceUrl).HasColumnName("source_url").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(sense => sense.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(sense => sense.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasMany(sense => sense.Translations).WithOne(translation => translation.Sense).HasForeignKey(translation => translation.SenseId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(sense => sense.Translations).HasField("_translations").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(sense => sense.Definitions).HasField("_definitions").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasAlternateKey(sense => new { sense.WordLexemeId, sense.Id }).HasName("AK_word_senses_owner_id");
        builder.HasIndex(sense => new { sense.WordLexemeId, sense.DisplayOrder });
        builder.HasIndex(sense => sense.SenseKey).IsUnique();

        builder.HasOne(sense => sense.WordLexeme).WithMany(lexeme => lexeme.Senses).HasForeignKey(sense => sense.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Language>().WithMany().HasForeignKey(sense => sense.DefinitionLanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(sense => sense.SourceId).OnDelete(DeleteBehavior.SetNull);
    }
}
