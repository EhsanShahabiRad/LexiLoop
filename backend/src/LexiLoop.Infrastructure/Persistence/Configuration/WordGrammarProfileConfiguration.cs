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

        builder.Property(grammarProfile => grammarProfile.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(grammarProfile => grammarProfile.WordId)
            .HasColumnName("word_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(grammarProfile => grammarProfile.PartOfSpeechId)
            .HasColumnName("part_of_speech_id")
            .HasColumnType(EntityConfigurationConstants.Uuid);

        builder.Property(grammarProfile => grammarProfile.Article)
            .HasColumnName("article")
            .HasMaxLength(40);

        builder.Property(grammarProfile => grammarProfile.Gender)
            .HasColumnName("gender")
            .HasMaxLength(40);

        builder.Property(grammarProfile => grammarProfile.PluralForm)
            .HasColumnName("plural_form")
            .HasMaxLength(160);

        builder.Property(grammarProfile => grammarProfile.AuxiliaryVerb)
            .HasColumnName("auxiliary_verb")
            .HasMaxLength(40);

        builder.Property(grammarProfile => grammarProfile.ComparativeForm)
            .HasColumnName("comparative_form")
            .HasMaxLength(160);

        builder.Property(grammarProfile => grammarProfile.SuperlativeForm)
            .HasColumnName("superlative_form")
            .HasMaxLength(160);

        builder.Property(grammarProfile => grammarProfile.IsIrregular)
            .HasColumnName("is_irregular")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(grammarProfile => grammarProfile.GrammarNote)
            .HasColumnName("grammar_note");

        builder.Property(grammarProfile => grammarProfile.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(grammarProfile => grammarProfile.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasIndex(grammarProfile => new { grammarProfile.WordId, grammarProfile.PartOfSpeechId })
            .IsUnique();

        builder.HasOne<Word>()
            .WithOne(word => word.GrammarProfile)
            .HasForeignKey<WordGrammarProfile>(grammarProfile => grammarProfile.WordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<PartOfSpeech>()
            .WithMany()
            .HasForeignKey(grammarProfile => grammarProfile.PartOfSpeechId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
