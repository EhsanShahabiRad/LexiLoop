using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryQueryCandidateConfiguration : IEntityTypeConfiguration<DictionaryQueryCandidate>
{
    public void Configure(EntityTypeBuilder<DictionaryQueryCandidate> builder)
    {
        builder.ToTable("dictionary_query_candidates", table =>
        {
            table.HasCheckConstraint("CK_dqc_text", "char_length(lemma) BETWEEN 1 AND 256 AND octet_length(lemma) <= 1024 AND page_candidate_reference ~ '^[A-Za-z][A-Za-z0-9_]{0,63}$'");
            table.HasCheckConstraint("CK_dqc_ordinal", "ordinal BETWEEN 1 AND 64");
            table.HasCheckConstraint("CK_dqc_pos", "part_of_speech_code IN ('adjective', 'adverb', 'interjection', 'numeral', 'pronoun', 'noun', 'verb', 'adposition', 'function_word', 'phrase')");
            table.HasCheckConstraint("CK_dqc_kind", "entry_kind IN ('word', 'phrase', 'expression', 'abbreviation', 'symbol')");
            table.HasCheckConstraint("CK_dqc_identity", "((part_of_speech_code = 'verb' AND identity_profile IS NOT NULL AND identity_profile = 'de-verb-lexical-identity-v1' AND variant_code IS NOT NULL AND variant_code IN ('simple', 'separable_prefix_stress', 'inseparable_stem_stress')) OR (part_of_speech_code <> 'verb' AND identity_profile IS NULL AND variant_code IS NULL))");
            table.HasCheckConstraint("CK_dqc_state", "state IN ('pending', 'working', 'usable', 'unsupported', 'blocked', 'failed') AND (part_of_speech_code = 'verb' OR state = 'unsupported') AND (state <> 'usable' OR word_lexeme_id IS NOT NULL)");
            table.HasCheckConstraint("CK_dqc_times", "updated_at_utc >= created_at_utc");
            table.HasCheckConstraint("CK_dqc_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
        });
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever().IsRequired();
        builder.Property(item => item.OperationId).HasColumnName("operation_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.PageId).HasColumnName("page_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.Ordinal).HasColumnName("ordinal").HasColumnType("integer").IsRequired();
        builder.Property(item => item.PageCandidateReference).HasColumnName("page_candidate_reference").HasColumnType("text").IsRequired();
        builder.Property(item => item.Lemma).HasColumnName("lemma").HasColumnType("text").IsRequired();
        builder.Property(item => item.PartOfSpeechCode).HasColumnName("part_of_speech_code").HasColumnType("text").IsRequired();
        builder.Property(item => item.EntryKind).HasColumnName("entry_kind").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.LexicalEntryKind).IsRequired();
        builder.Property(item => item.IdentityProfile).HasColumnName("identity_profile").HasColumnType("text");
        builder.Property(item => item.VariantCode).HasColumnName("variant_code").HasColumnType("text");
        builder.Property(item => item.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType("uuid");
        builder.Property(item => item.State).HasColumnName("state").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.CandidateState).IsRequired();
        builder.Property(item => item.LastFailureCode).HasColumnName("last_failure_code").HasColumnType("text");
        builder.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasAlternateKey(item => new { item.OperationId, item.Id }).HasName("UX_dqc_scope");
        builder.HasIndex(item => new { item.OperationId, item.Ordinal }).IsUnique().HasDatabaseName("UX_dqc_ordinal");
        builder.HasIndex(item => new { item.PageId, item.PageCandidateReference }).IsUnique().HasDatabaseName("UX_dqc_page_ref");
        builder.HasIndex(item => new { item.OperationId, item.Lemma, item.PartOfSpeechCode, item.EntryKind, item.IdentityProfile, item.VariantCode }).IsUnique().HasFilter("part_of_speech_code='verb'").HasDatabaseName("UX_dqc_verb_identity");
        builder.HasIndex(item => new { item.OperationId, item.Lemma, item.PartOfSpeechCode, item.EntryKind }).IsUnique().HasFilter("part_of_speech_code<>'verb'").HasDatabaseName("UX_dqc_other_identity");
        builder.HasIndex(item => new { item.OperationId, item.WordLexemeId }).IsUnique().HasFilter("word_lexeme_id IS NOT NULL").HasDatabaseName("UX_dqc_owner");
        builder.HasIndex(item => new { item.State, item.OperationId, item.Ordinal }).HasDatabaseName("IX_dqc_pending");

        builder.HasOne<DictionaryQueryOperation>().WithMany().HasForeignKey(item => item.OperationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_candidates_1");
        builder.HasOne<DictionaryQueryPage>().WithMany().HasForeignKey(item => new { item.OperationId, item.PageId }).HasPrincipalKey(parent => new { parent.OperationId, parent.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_candidates_2");
        builder.HasOne<WordLexeme>().WithMany().HasForeignKey(item => item.WordLexemeId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_candidates_3");
    }
}
