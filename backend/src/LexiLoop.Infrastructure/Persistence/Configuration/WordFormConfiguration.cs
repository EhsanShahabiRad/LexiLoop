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

        builder.Property(wordForm => wordForm.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(wordForm => wordForm.WordId)
            .HasColumnName("word_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(wordForm => wordForm.PartOfSpeechId)
            .HasColumnName("part_of_speech_id")
            .HasColumnType(EntityConfigurationConstants.Uuid);

        builder.Property(wordForm => wordForm.FormType)
            .HasColumnName("form_type")
            .HasMaxLength(80)
            .IsRequired();

        builder.Property(wordForm => wordForm.FormText)
            .HasColumnName("form_text")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(wordForm => wordForm.NormalizedForm)
            .HasColumnName("normalized_form")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(wordForm => wordForm.Tense)
            .HasColumnName("tense")
            .HasMaxLength(40);

        builder.Property(wordForm => wordForm.Mood)
            .HasColumnName("mood")
            .HasMaxLength(40);

        builder.Property(wordForm => wordForm.GrammaticalPerson)
            .HasColumnName("grammatical_person")
            .HasMaxLength(20);

        builder.Property(wordForm => wordForm.GrammaticalNumber)
            .HasColumnName("grammatical_number")
            .HasMaxLength(20);

        builder.Property(wordForm => wordForm.GrammaticalCase)
            .HasColumnName("grammatical_case")
            .HasMaxLength(40);

        builder.Property(wordForm => wordForm.Gender)
            .HasColumnName("gender")
            .HasMaxLength(40);

        builder.Property(wordForm => wordForm.Note)
            .HasColumnName("note");

        builder.Property(wordForm => wordForm.SortOrder)
            .HasColumnName("sort_order")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(wordForm => wordForm.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(wordForm => wordForm.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasIndex(wordForm => new
            {
                wordForm.WordId,
                wordForm.FormType,
                wordForm.NormalizedForm,
                wordForm.Tense,
                wordForm.Mood,
                wordForm.GrammaticalPerson,
                wordForm.GrammaticalNumber,
                wordForm.GrammaticalCase,
                wordForm.Gender
            })
            .IsUnique();

        builder.HasOne<Word>()
            .WithMany(word => word.Forms)
            .HasForeignKey(wordForm => wordForm.WordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<PartOfSpeech>()
            .WithMany()
            .HasForeignKey(wordForm => wordForm.PartOfSpeechId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
