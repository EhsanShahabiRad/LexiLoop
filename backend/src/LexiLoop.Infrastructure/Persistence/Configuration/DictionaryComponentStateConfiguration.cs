using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryComponentStateConfiguration : IEntityTypeConfiguration<DictionaryComponentState>
{
    public void Configure(EntityTypeBuilder<DictionaryComponentState> builder)
    {
        builder.ToTable("dictionary_component_states", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_dictionary_component_states_valid_scope",
                "((\"component_type\" IN ('sense_inventory', 'grammar_morphology', 'pronunciations') " +
                "AND \"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL) OR " +
                "(\"component_type\" IN ('translations', 'sense_details', 'sense_definitions', 'examples') " +
                "AND \"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL) OR " +
                "(\"component_type\" = 'lexical_relations' AND \"reference_language_id\" IS NULL))");
            tableBuilder.HasCheckConstraint(
                "CK_dictionary_component_states_content_revision_positive",
                "\"content_revision\" > 0");
            tableBuilder.HasCheckConstraint(
                "CK_dictionary_component_states_reviewed_revision_valid",
                "\"reviewed_revision\" IS NULL OR " +
                "(\"reviewed_revision\" > 0 AND \"reviewed_revision\" <= \"content_revision\")");
        });

        builder.HasKey(state => state.Id);

        builder.Property(state => state.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(state => state.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(state => state.WordSenseId).HasColumnName("word_sense_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(state => state.ReferenceLanguageId).HasColumnName("reference_language_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(state => state.ComponentType).HasColumnName("component_type").HasColumnType(EntityConfigurationConstants.Text).HasConversion(EnumConversions.DictionaryComponentTypeConverter).IsRequired();
        builder.Property(state => state.CoverageStatus).HasColumnName("coverage_status").HasColumnType(EntityConfigurationConstants.Text).HasConversion(EnumConversions.DictionaryComponentCoverageStatusConverter).IsRequired();
        builder.Property(state => state.ReviewStatus).HasColumnName("review_status").HasColumnType(EntityConfigurationConstants.Text).HasConversion(EnumConversions.DictionaryComponentReviewStatusConverter).IsRequired();
        builder.Property(state => state.ContentRevision).HasColumnName("content_revision").IsRequired();
        builder.Property(state => state.ReviewedRevision).HasColumnName("reviewed_revision");
        builder.Property(state => state.CompletenessProfileVersion).HasColumnName("completeness_profile_version").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(state => state.LastReviewSourceId).HasColumnName("last_review_source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(state => state.LastReviewedAtUtc).HasColumnName("last_reviewed_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);
        builder.Property(state => state.NextReviewAtUtc).HasColumnName("next_review_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);
        builder.Property(state => state.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(state => state.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(state => new { state.WordLexemeId, state.ComponentType })
            .IsUnique()
            .HasFilter("\"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL");
        builder.HasIndex(state => new { state.WordSenseId, state.ComponentType })
            .IsUnique()
            .HasFilter("\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NULL");
        builder.HasIndex(state => new { state.WordSenseId, state.ReferenceLanguageId, state.ComponentType })
            .IsUnique()
            .HasFilter("\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL");
        builder.HasIndex(state => new { state.CoverageStatus, state.ReviewStatus });
        builder.HasIndex(state => state.NextReviewAtUtc);

        builder.HasOne(state => state.WordLexeme)
            .WithMany(lexeme => lexeme.ComponentStates)
            .HasForeignKey(state => state.WordLexemeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(state => state.WordSense)
            .WithMany()
            .HasForeignKey(state => state.WordSenseId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(state => state.ReferenceLanguageId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>()
            .WithMany()
            .HasForeignKey(state => state.LastReviewSourceId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
