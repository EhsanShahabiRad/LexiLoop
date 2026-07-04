using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordFormConfiguration : IEntityTypeConfiguration<WordForm>
{
    public void Configure(EntityTypeBuilder<WordForm> builder)
    {
        builder.ToTable("word_forms");

        builder.HasKey(wordForm => wordForm.Id);

        builder.Property(wordForm => wordForm.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(wordForm => wordForm.WordId).HasColumnName("word_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(wordForm => wordForm.SenseId).HasColumnName("sense_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(wordForm => wordForm.PartOfSpeechId).HasColumnName("part_of_speech_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(wordForm => wordForm.FormType).HasColumnName("form_type").HasMaxLength(80).IsRequired();
        builder.Property(wordForm => wordForm.FormText).HasColumnName("form_text").HasMaxLength(200).IsRequired();
        builder.Property(wordForm => wordForm.NormalizedFormText).HasColumnName("normalized_form_text").HasMaxLength(200).IsRequired();
        builder.Property(wordForm => wordForm.Tense).HasColumnName("tense").HasMaxLength(40);
        builder.Property(wordForm => wordForm.Mood).HasColumnName("mood").HasMaxLength(40);
        builder.Property(wordForm => wordForm.GrammaticalPerson).HasColumnName("grammatical_person").HasMaxLength(20);
        builder.Property(wordForm => wordForm.GrammaticalNumber).HasColumnName("grammatical_number").HasMaxLength(20);
        builder.Property(wordForm => wordForm.GrammaticalGender).HasColumnName("grammatical_gender").HasMaxLength(40);
        builder.Property(wordForm => wordForm.GrammaticalCase).HasColumnName("grammatical_case").HasMaxLength(40);
        builder.Property(wordForm => wordForm.Degree).HasColumnName("degree").HasMaxLength(40);
        builder.Property(wordForm => wordForm.GrammarNote).HasColumnName("grammar_note");
        builder.Property(wordForm => wordForm.FeaturesJson).HasColumnName("features_json").HasColumnType("jsonb");
        builder.Property(wordForm => wordForm.DisplayOrder).HasColumnName("display_order").HasDefaultValue(0).IsRequired();
        builder.Property(wordForm => wordForm.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(wordForm => wordForm.ImportBatchId).HasColumnName("import_batch_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(wordForm => wordForm.SourceFormId).HasColumnName("source_form_id").HasMaxLength(240);
        builder.Property(wordForm => wordForm.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(wordForm => wordForm.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(wordForm => new { wordForm.WordId, wordForm.NormalizedFormText });
        builder.HasIndex(wordForm => new { wordForm.WordId, wordForm.SenseId });
        builder.HasIndex(wordForm => new { wordForm.WordId, wordForm.FormType, wordForm.NormalizedFormText });
        builder.HasIndex(wordForm => new { wordForm.WordId, wordForm.DisplayOrder });
        builder.HasIndex(wordForm => wordForm.NormalizedFormText);

        builder.HasOne<Word>().WithMany(word => word.Forms).HasForeignKey(wordForm => wordForm.WordId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WordSense>().WithMany().HasForeignKey(wordForm => wordForm.SenseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PartOfSpeech>().WithMany().HasForeignKey(wordForm => wordForm.PartOfSpeechId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(wordForm => wordForm.SourceId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<DictionaryImportBatch>().WithMany().HasForeignKey(wordForm => wordForm.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
    }
}
