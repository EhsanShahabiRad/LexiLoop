using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordGrammarProfileConfiguration : IEntityTypeConfiguration<WordGrammarProfile>
{
    public void Configure(EntityTypeBuilder<WordGrammarProfile> builder)
    {
        builder.ToTable("word_grammar_profiles");
        builder.HasKey(profile => profile.Id);

        builder.Property(profile => profile.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(profile => profile.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(profile => profile.ProfileType).HasColumnName("profile_type").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(profile => profile.CoverageStatus).HasColumnName("coverage_status").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(profile => profile.Article).HasColumnName("article").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(profile => profile.GrammaticalGender).HasColumnName("grammatical_gender").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(profile => profile.PrimaryAuxiliaryVerb).HasColumnName("primary_auxiliary_verb").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(profile => profile.IsIrregular).HasColumnName("is_irregular");
        builder.Property(profile => profile.IsReflexive).HasColumnName("is_reflexive");
        builder.Property(profile => profile.IsSeparable).HasColumnName("is_separable");
        builder.Property(profile => profile.Transitivity).HasColumnName("transitivity").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(profile => profile.ConjugationClass).HasColumnName("conjugation_class").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(profile => profile.Notes).HasColumnName("notes").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(profile => profile.FeaturesJson).HasColumnName("features_json").HasColumnType(EntityConfigurationConstants.Jsonb);
        builder.Property(profile => profile.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(profile => profile.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(profile => profile.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(profile => new { profile.WordLexemeId, profile.ProfileType }).IsUnique();
        builder.HasIndex(profile => new { profile.WordLexemeId, profile.CoverageStatus });

        builder.HasOne(profile => profile.WordLexeme).WithMany(lexeme => lexeme.GrammarProfiles).HasForeignKey(profile => profile.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(profile => profile.SourceId).OnDelete(DeleteBehavior.SetNull);
    }
}
