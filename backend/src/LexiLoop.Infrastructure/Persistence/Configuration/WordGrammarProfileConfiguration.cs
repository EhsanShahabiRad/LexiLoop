using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordGrammarProfileConfiguration : IEntityTypeConfiguration<WordGrammarProfile>
{
    public void Configure(EntityTypeBuilder<WordGrammarProfile> builder)
    {
        builder.ToTable("word_grammar_profiles");

        builder.HasKey(grammarProfile => grammarProfile.Id);

        builder.Property(grammarProfile => grammarProfile.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(grammarProfile => grammarProfile.WordId).HasColumnName("word_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(grammarProfile => grammarProfile.SenseId).HasColumnName("sense_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(grammarProfile => grammarProfile.PartOfSpeechId).HasColumnName("part_of_speech_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(grammarProfile => grammarProfile.Article).HasColumnName("article").HasMaxLength(40);
        builder.Property(grammarProfile => grammarProfile.GrammaticalGender).HasColumnName("grammatical_gender").HasMaxLength(40);
        builder.Property(grammarProfile => grammarProfile.PluralForm).HasColumnName("plural_form").HasMaxLength(160);
        builder.Property(grammarProfile => grammarProfile.AuxiliaryVerb).HasColumnName("auxiliary_verb").HasMaxLength(40);
        builder.Property(grammarProfile => grammarProfile.IsIrregular).HasColumnName("is_irregular");
        builder.Property(grammarProfile => grammarProfile.IsReflexive).HasColumnName("is_reflexive");
        builder.Property(grammarProfile => grammarProfile.IsSeparable).HasColumnName("is_separable");
        builder.Property(grammarProfile => grammarProfile.Transitivity).HasColumnName("transitivity").HasMaxLength(80);
        builder.Property(grammarProfile => grammarProfile.ConjugationClass).HasColumnName("conjugation_class").HasMaxLength(80);
        builder.Property(grammarProfile => grammarProfile.Comparative).HasColumnName("comparative").HasMaxLength(160);
        builder.Property(grammarProfile => grammarProfile.Superlative).HasColumnName("superlative").HasMaxLength(160);
        builder.Property(grammarProfile => grammarProfile.Notes).HasColumnName("notes");
        builder.Property(grammarProfile => grammarProfile.FeaturesJson).HasColumnName("features_json").HasColumnType("jsonb");
        builder.Property(grammarProfile => grammarProfile.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(grammarProfile => grammarProfile.ImportBatchId).HasColumnName("import_batch_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(grammarProfile => grammarProfile.SourceProfileId).HasColumnName("source_profile_id").HasMaxLength(240);
        builder.Property(grammarProfile => grammarProfile.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(grammarProfile => grammarProfile.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(grammarProfile => grammarProfile.WordId);
        builder.HasIndex(grammarProfile => new { grammarProfile.WordId, grammarProfile.SenseId });
        builder.HasIndex(grammarProfile => new { grammarProfile.WordId, grammarProfile.PartOfSpeechId });

        builder.HasOne<Word>().WithMany(word => word.GrammarProfiles).HasForeignKey(grammarProfile => grammarProfile.WordId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WordSense>().WithMany().HasForeignKey(grammarProfile => grammarProfile.SenseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PartOfSpeech>().WithMany().HasForeignKey(grammarProfile => grammarProfile.PartOfSpeechId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(grammarProfile => grammarProfile.SourceId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<DictionaryImportBatch>().WithMany().HasForeignKey(grammarProfile => grammarProfile.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
    }
}
