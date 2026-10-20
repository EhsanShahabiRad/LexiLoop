using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordFormConfiguration : IEntityTypeConfiguration<WordForm>
{
    public void Configure(EntityTypeBuilder<WordForm> builder)
    {
        builder.ToTable("word_forms");
        builder.HasKey(form => form.Id);

        builder.Property(form => form.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(form => form.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(form => form.FormType).HasColumnName("form_type").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(form => form.FormText).HasColumnName("form_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(form => form.NormalizedFormText).HasColumnName("normalized_form_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(form => form.SearchText).HasColumnName("search_text").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(form => form.Tense).HasColumnName("tense").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(form => form.Mood).HasColumnName("mood").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(form => form.GrammaticalPerson).HasColumnName("grammatical_person").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(form => form.GrammaticalNumber).HasColumnName("grammatical_number").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(form => form.GrammaticalGender).HasColumnName("grammatical_gender").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(form => form.GrammaticalCase).HasColumnName("grammatical_case").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(form => form.Degree).HasColumnName("degree").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(form => form.GrammarNote).HasColumnName("grammar_note").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(form => form.FeaturesJson).HasColumnName("features_json").HasColumnType(EntityConfigurationConstants.Jsonb);
        builder.Property(form => form.DisplayOrder).HasColumnName("display_order").IsRequired();
        builder.Property(form => form.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(form => form.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(form => form.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(form => new { form.WordLexemeId, form.DisplayOrder });
        builder.HasIndex(form => new { form.WordLexemeId, form.FormType, form.NormalizedFormText });
        builder.HasIndex(form => form.SearchText);

        builder.HasOne(form => form.WordLexeme).WithMany(lexeme => lexeme.Forms).HasForeignKey(form => form.WordLexemeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(form => form.SourceId).OnDelete(DeleteBehavior.SetNull);
    }
}
