using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordLexemeConfiguration : IEntityTypeConfiguration<WordLexeme>
{
    public void Configure(EntityTypeBuilder<WordLexeme> builder)
    {
        builder.ToTable("word_lexemes");
        builder.HasKey(lexeme => lexeme.Id);

        builder.Property(lexeme => lexeme.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(lexeme => lexeme.WordId).HasColumnName("word_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(lexeme => lexeme.PartOfSpeechId).HasColumnName("part_of_speech_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(lexeme => lexeme.EntryKind).HasColumnName("entry_kind").HasColumnType(EntityConfigurationConstants.Text).HasConversion(EnumConversions.LexicalEntryKindConverter).IsRequired();
        builder.Property(lexeme => lexeme.LexemeKey).HasColumnName("lexeme_key").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(lexeme => lexeme.CoverageStatus).HasColumnName("coverage_status").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(lexeme => lexeme.FeaturesJson).HasColumnName("features_json").HasColumnType(EntityConfigurationConstants.Jsonb);
        builder.Property(lexeme => lexeme.DisplayOrder).HasColumnName("display_order").IsRequired();
        builder.Property(lexeme => lexeme.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(lexeme => lexeme.SourceUrl).HasColumnName("source_url").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(lexeme => lexeme.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(lexeme => lexeme.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasMany(lexeme => lexeme.Senses).WithOne(sense => sense.WordLexeme).HasForeignKey(sense => sense.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(lexeme => lexeme.Forms).WithOne(form => form.WordLexeme).HasForeignKey(form => form.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(lexeme => lexeme.GrammarProfiles).WithOne(profile => profile.WordLexeme).HasForeignKey(profile => profile.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(lexeme => lexeme.ExampleSentences).WithOne(example => example.WordLexeme).HasForeignKey(example => example.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(lexeme => lexeme.Pronunciations).WithOne(pronunciation => pronunciation.WordLexeme).HasForeignKey(pronunciation => pronunciation.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(lexeme => lexeme.LexicalRelations).WithOne(relation => relation.SourceWordLexeme).HasForeignKey(relation => relation.SourceWordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(lexeme => lexeme.ComponentStates).WithOne(state => state.WordLexeme).HasForeignKey(state => state.WordLexemeId).OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(lexeme => lexeme.Senses).HasField("_senses").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(lexeme => lexeme.Forms).HasField("_forms").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(lexeme => lexeme.GrammarProfiles).HasField("_grammarProfiles").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(lexeme => lexeme.ExampleSentences).HasField("_exampleSentences").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(lexeme => lexeme.Pronunciations).HasField("_pronunciations").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(lexeme => lexeme.LexicalRelations).HasField("_lexicalRelations").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(lexeme => lexeme.ComponentStates).HasField("_componentStates").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(lexeme => new { lexeme.WordId, lexeme.DisplayOrder });
        builder.HasIndex(lexeme => new { lexeme.WordId, lexeme.PartOfSpeechId, lexeme.EntryKind });
        builder.HasIndex(lexeme => lexeme.LexemeKey).IsUnique();

        builder.HasOne(lexeme => lexeme.Word).WithMany(word => word.Lexemes).HasForeignKey(lexeme => lexeme.WordId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PartOfSpeech>().WithMany().HasForeignKey(lexeme => lexeme.PartOfSpeechId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(lexeme => lexeme.SourceId).OnDelete(DeleteBehavior.SetNull);
    }
}
