using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordSenseDefinitionConfiguration : IEntityTypeConfiguration<WordSenseDefinition>
{
    public void Configure(EntityTypeBuilder<WordSenseDefinition> builder)
    {
        builder.ToTable("word_sense_definitions", table =>
        {
            table.HasCheckConstraint("CK_word_sense_definitions_text", "definition_text = btrim(definition_text) AND char_length(definition_text) BETWEEN 1 AND 512");
            table.HasCheckConstraint("CK_word_sense_definitions_normalized", "normalized_definition_text = btrim(normalized_definition_text) AND char_length(normalized_definition_text) BETWEEN 1 AND 512");
        });
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
        builder.Property(d => d.WordSenseId).HasColumnName("word_sense_id").HasColumnType("uuid").IsRequired();
        builder.Property(d => d.LanguageId).HasColumnName("language_id").HasColumnType("uuid").IsRequired();
        builder.Property(d => d.DefinitionText).HasColumnName("definition_text").HasColumnType("text").IsRequired();
        builder.Property(d => d.NormalizedDefinitionText).HasColumnName("normalized_definition_text").HasColumnType("text").IsRequired();
        builder.Property(d => d.SourceId).HasColumnName("source_id").HasColumnType("uuid");
        builder.Property(d => d.SourceUrl).HasColumnName("source_url").HasColumnType("text");
        builder.Property(d => d.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(d => d.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.HasIndex(d => new { d.WordSenseId, d.LanguageId }).IsUnique().HasDatabaseName("UX_word_sense_definitions_scope");
        builder.HasIndex(d => d.LanguageId).HasDatabaseName("IX_word_sense_definitions_language");
        builder.HasIndex(d => d.SourceId).HasDatabaseName("IX_word_sense_definitions_source");
        builder.HasOne(d => d.Sense).WithMany(s => s.Definitions).HasForeignKey(d => d.WordSenseId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_word_sense_definitions_sense");
        builder.HasOne<Language>().WithMany().HasForeignKey(d => d.LanguageId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_word_sense_definitions_language");
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(d => d.SourceId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_word_sense_definitions_source");
        builder.Navigation(d => d.Sense);
    }
}
