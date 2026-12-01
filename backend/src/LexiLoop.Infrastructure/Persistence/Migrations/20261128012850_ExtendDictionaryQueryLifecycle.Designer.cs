using System;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(LexiLoopDbContext))]
    [Migration("20261128012850_ExtendDictionaryQueryLifecycle")]
    partial class ExtendDictionaryQueryLifecycle
    {
        protected override void BuildTargetModel(ModelBuilder modelBuilder)
        {
#pragma warning disable 612, 618
            modelBuilder
                .HasAnnotation("ProductVersion", "10.0.0")
                .HasAnnotation("Relational:MaxIdentifierLength", 63);

            NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

            modelBuilder.Entity("LexiLoop.Domain.Models.Collections.Collection", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("Color")
                        .HasColumnType("text")
                        .HasColumnName("color");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<bool>("IsSystem")
                        .HasColumnType("boolean")
                        .HasColumnName("is_system");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("kind");

                    b.Property<Guid>("LanguagePairId")
                        .HasColumnType("uuid")
                        .HasColumnName("language_pair_id");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("name");

                    b.Property<string>("NormalizedName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_name");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("LanguagePairId", "NormalizedName")
                        .IsUnique();

                    b.ToTable("collections", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Collections.CollectionItem", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("AddedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("added_at_utc");

                    b.Property<Guid>("CollectionId")
                        .HasColumnType("uuid")
                        .HasColumnName("collection_id");

                    b.Property<Guid>("UserMeaningId")
                        .HasColumnType("uuid")
                        .HasColumnName("user_meaning_id");

                    b.HasKey("Id");

                    b.HasIndex("CollectionId", "UserMeaningId")
                        .IsUnique();

                    b.ToTable("collection_items", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Collections.CollectionTag", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<Guid>("CollectionId")
                        .HasColumnType("uuid")
                        .HasColumnName("collection_id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("name");

                    b.Property<string>("NormalizedName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_name");

                    b.HasKey("Id");

                    b.HasIndex("CollectionId", "NormalizedName")
                        .IsUnique();

                    b.ToTable("collection_tags", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryAiWorkItem", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<int>("AttemptCount")
                        .HasColumnType("integer")
                        .HasColumnName("attempt_count");

                    b.Property<DateTime?>("CompletedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("completed_at_utc");

                    b.Property<string>("CompletenessProfileVersion")
                        .HasColumnType("text")
                        .HasColumnName("completeness_profile_version");

                    b.Property<Guid?>("ComponentStateId")
                        .HasColumnType("uuid")
                        .HasColumnName("component_state_id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("LastFailureCode")
                        .HasColumnType("text")
                        .HasColumnName("last_failure_code");

                    b.Property<Guid>("LearningLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("learning_language_id");

                    b.Property<DateTime?>("LeaseExpiresAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("lease_expires_at_utc");

                    b.Property<Guid?>("LeaseToken")
                        .HasColumnType("uuid")
                        .HasColumnName("lease_token");

                    b.Property<string>("NormalizedQueryText")
                        .HasColumnType("text")
                        .HasColumnName("normalized_query_text");

                    b.Property<string>("OperationKey")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("operation_key");

                    b.Property<Guid?>("ProviderSourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("provider_source_id");

                    b.Property<Guid?>("QueryLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("query_language_id");

                    b.Property<Guid>("ReferenceLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("reference_language_id");

                    b.Property<int?>("RequestedContentRevision")
                        .HasColumnType("integer")
                        .HasColumnName("requested_content_revision");

                    b.Property<DateTime?>("RetentionExpiresAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("retention_expires_at_utc");

                    b.Property<string>("SchemaVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("schema_version");

                    b.Property<string>("Stage")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("stage");

                    b.Property<DateTime?>("StartedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("started_at_utc");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("status");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("OperationKey")
                        .IsUnique()
                        .HasFilter("\"status\" IN ('pending', 'in_progress')");

                    b.HasIndex("RetentionExpiresAtUtc");

                    b.HasIndex("ComponentStateId", "Status");

                    b.HasIndex("Stage", "Status");

                    b.HasIndex("Status", "LeaseExpiresAtUtc");

                    b.ToTable("dictionary_ai_work_items", null, t =>
                        {
                            t.HasCheckConstraint("CK_dictionary_ai_work_items_attempt_count_non_negative", "\"attempt_count\" >= 0");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryComponentState", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CompletenessProfileVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("completeness_profile_version");

                    b.Property<string>("ComponentType")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("component_type");

                    b.Property<int>("ContentRevision")
                        .HasColumnType("integer")
                        .HasColumnName("content_revision");

                    b.Property<string>("CoverageStatus")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("coverage_status");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<Guid?>("LastReviewSourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("last_review_source_id");

                    b.Property<DateTime?>("LastReviewedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("last_reviewed_at_utc");

                    b.Property<DateTime?>("NextReviewAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("next_review_at_utc");

                    b.Property<Guid?>("ReferenceLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("reference_language_id");

                    b.Property<string>("ReviewStatus")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("review_status");

                    b.Property<int?>("ReviewedRevision")
                        .HasColumnType("integer")
                        .HasColumnName("reviewed_revision");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<Guid>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.Property<Guid?>("WordSenseId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_sense_id");

                    b.HasKey("Id");

                    b.HasIndex("NextReviewAtUtc");

                    b.HasIndex("CoverageStatus", "ReviewStatus");

                    b.HasIndex("WordLexemeId", "ComponentType")
                        .IsUnique()
                        .HasFilter("\"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL");

                    b.HasIndex("WordSenseId", "ComponentType")
                        .IsUnique()
                        .HasFilter("\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NULL");

                    b.HasIndex("WordSenseId", "ReferenceLanguageId", "ComponentType")
                        .IsUnique()
                        .HasFilter("\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL");

                    b.ToTable("dictionary_component_states", null, t =>
                        {
                            t.HasCheckConstraint("CK_dictionary_component_states_content_revision_positive", "\"content_revision\" > 0");

                            t.HasCheckConstraint("CK_dictionary_component_states_reviewed_revision_valid", "\"reviewed_revision\" IS NULL OR (\"reviewed_revision\" > 0 AND \"reviewed_revision\" <= \"content_revision\")");

                            t.HasCheckConstraint("CK_dictionary_component_states_valid_scope", "((\"component_type\" IN ('sense_inventory', 'grammar_morphology', 'pronunciations') AND \"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL) OR (\"component_type\" IN ('translations', 'examples') AND \"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL) OR (\"component_type\" = 'lexical_relations' AND \"reference_language_id\" IS NULL))");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryCorrectionProposal", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("BaseSnapshot")
                        .IsRequired()
                        .HasColumnType("jsonb")
                        .HasColumnName("base_snapshot");

                    b.Property<string>("CaptureContractVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("capture_contract_version");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("OperationKind")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("operation_kind");

                    b.Property<Guid>("ReferenceLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("reference_language_id");

                    b.Property<DateTime?>("StaleAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("stale_at_utc");

                    b.Property<string>("StaleReasonCode")
                        .HasColumnType("text")
                        .HasColumnName("stale_reason_code");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("status");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<Guid>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.HasKey("Id");

                    b.HasIndex("Status", "CreatedAtUtc", "Id")
                        .HasDatabaseName("IX_dictionary_correction_proposals_status_created");

                    b.HasIndex("WordLexemeId", "ReferenceLanguageId", "OperationKind")
                        .IsUnique()
                        .HasDatabaseName("UX_dictionary_correction_proposals_pending_scope")
                        .HasFilter("\"status\" = 'pending'");

                    b.HasIndex("WordLexemeId", "ReferenceLanguageId", "Status")
                        .HasDatabaseName("IX_dictionary_correction_proposals_owner_status");

                    b.ToTable("dictionary_correction_proposals", null, t =>
                        {
                            t.HasCheckConstraint("CK_dictionary_correction_proposals_base_object", "jsonb_typeof(base_snapshot) = 'object'");

                            t.HasCheckConstraint("CK_dictionary_correction_proposals_base_size", "octet_length(base_snapshot::text) <= 131072");

                            t.HasCheckConstraint("CK_dictionary_correction_proposals_operation", "operation_kind IN ('sense_inventory', 'translation_completion', 'grammar_morphology', 'lexical_relations', 'pronunciation', 'core_coverage')");

                            t.HasCheckConstraint("CK_dictionary_correction_proposals_stale_state", "((status = 'pending' AND stale_at_utc IS NULL AND stale_reason_code IS NULL) OR (status = 'stale' AND stale_at_utc IS NOT NULL AND stale_reason_code IS NOT NULL AND stale_reason_code IN ('canonical_context_changed', 'profile_changed', 'owner_context_unavailable') AND created_at_utc <= stale_at_utc AND stale_at_utc <= updated_at_utc))");

                            t.HasCheckConstraint("CK_dictionary_correction_proposals_status", "status IN ('pending', 'stale')");

                            t.HasCheckConstraint("CK_dictionary_correction_proposals_timestamps", "created_at_utc <= updated_at_utc");

                            t.HasCheckConstraint("CK_dictionary_correction_proposals_version", "capture_contract_version = 'lexiloop-correction-capture-v1'");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryCorrectionProposalRevision", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<Guid>("CaptureId")
                        .HasColumnType("uuid")
                        .HasColumnName("capture_id");

                    b.Property<string>("ConfiguredModel")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("configured_model");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("LimitsVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("limits_version");

                    b.Property<Guid?>("OriginWorkItemId")
                        .HasColumnType("uuid")
                        .HasColumnName("origin_work_item_id");

                    b.Property<string>("ProfileVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("profile_version");

                    b.Property<string>("PromptVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("prompt_version");

                    b.Property<Guid>("ProposalId")
                        .HasColumnType("uuid")
                        .HasColumnName("proposal_id");

                    b.Property<string>("ProposalPayload")
                        .IsRequired()
                        .HasColumnType("jsonb")
                        .HasColumnName("proposal_payload");

                    b.Property<string>("ProviderId")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("provider_id");

                    b.Property<string>("ProviderSchemaVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("provider_schema_version");

                    b.Property<string>("ReturnedModel")
                        .HasColumnType("text")
                        .HasColumnName("returned_model");

                    b.Property<int>("RevisionNumber")
                        .HasColumnType("integer")
                        .HasColumnName("revision_number");

                    b.HasKey("Id");

                    b.HasIndex("CaptureId")
                        .IsUnique()
                        .HasDatabaseName("UX_dictionary_correction_revisions_capture");

                    b.HasIndex("OriginWorkItemId")
                        .HasDatabaseName("IX_dictionary_correction_revisions_work");

                    b.HasIndex("ProposalId", "RevisionNumber")
                        .IsUnique()
                        .HasDatabaseName("UX_dictionary_correction_revisions_proposal_revision");

                    b.ToTable("dictionary_correction_proposal_revisions", null, t =>
                        {
                            t.HasCheckConstraint("CK_dictionary_correction_revisions_limits", "limits_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_model", "configured_model ~ '^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$'");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_number", "revision_number BETWEEN 1 AND 4");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_payload_object", "jsonb_typeof(proposal_payload) = 'object'");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_payload_size", "octet_length(proposal_payload::text) <= 65536");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_profile", "profile_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_prompt", "prompt_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_provider", "provider_id ~ '^[A-Za-z][A-Za-z0-9_.-]{0,63}$'");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_returned_model", "(returned_model IS NULL OR returned_model ~ '^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$')");

                            t.HasCheckConstraint("CK_dictionary_correction_revisions_schema", "provider_schema_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryAttempt", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<int?>("ActualInputTokens")
                        .HasColumnType("integer")
                        .HasColumnName("actual_input_tokens");

                    b.Property<int?>("ActualOutputTokens")
                        .HasColumnType("integer")
                        .HasColumnName("actual_output_tokens");

                    b.Property<int?>("ActualReasoningTokens")
                        .HasColumnType("integer")
                        .HasColumnName("actual_reasoning_tokens");

                    b.Property<decimal?>("ActualUsd")
                        .HasColumnType("numeric(18,8)")
                        .HasColumnName("actual_usd");

                    b.Property<int>("AttemptNumber")
                        .HasColumnType("integer")
                        .HasColumnName("attempt_number");

                    b.Property<Guid?>("CountAttemptId")
                        .HasColumnType("uuid")
                        .HasColumnName("count_attempt_id");

                    b.Property<int?>("CountedInputTokens")
                        .HasColumnType("integer")
                        .HasColumnName("counted_input_tokens");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<DateTime?>("DispatchedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("dispatched_at_utc");

                    b.Property<Guid>("JobId")
                        .HasColumnType("uuid")
                        .HasColumnName("job_id");

                    b.Property<string>("LastFailureCode")
                        .HasColumnType("text")
                        .HasColumnName("last_failure_code");

                    b.Property<string>("ModelCode")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("model_code");

                    b.Property<Guid>("OperationId")
                        .HasColumnType("uuid")
                        .HasColumnName("operation_id");

                    b.Property<string>("RatePolicyVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("rate_policy_version");

                    b.Property<string>("RequestKind")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("request_kind");

                    b.Property<int>("ReservedInputTokens")
                        .HasColumnType("integer")
                        .HasColumnName("reserved_input_tokens");

                    b.Property<int>("ReservedOutputTokens")
                        .HasColumnType("integer")
                        .HasColumnName("reserved_output_tokens");

                    b.Property<decimal>("ReservedUsd")
                        .HasColumnType("numeric(18,8)")
                        .HasColumnName("reserved_usd");

                    b.Property<DateTime?>("SettledAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("settled_at_utc");

                    b.Property<string>("State")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("state");

                    b.HasKey("Id");

                    b.HasIndex("State", "DispatchedAtUtc")
                        .HasDatabaseName("IX_dqa_recovery");

                    b.HasIndex("JobId", "RequestKind", "AttemptNumber")
                        .IsUnique()
                        .HasDatabaseName("UX_dqa_sequence");

                    b.HasIndex("OperationId", "State", "JobId")
                        .HasDatabaseName("IX_dqa_budget");

                    b.ToTable("dictionary_query_attempts", null, t =>
                        {
                            t.HasCheckConstraint("CK_dqa_kind", "request_kind IN ('input_count', 'generation')");

                            t.HasCheckConstraint("CK_dqa_metadata", "(char_length(model_code) BETWEEN 1 AND 128 AND octet_length(model_code) = char_length(model_code)) AND (char_length(rate_policy_version) BETWEEN 1 AND 64 AND octet_length(rate_policy_version) = char_length(rate_policy_version))");

                            t.HasCheckConstraint("CK_dqa_nonnegative", "reserved_usd >= 0 AND (actual_input_tokens IS NULL OR actual_input_tokens > 0) AND (actual_output_tokens IS NULL OR actual_output_tokens >= 0) AND (actual_reasoning_tokens IS NULL OR actual_reasoning_tokens >= 0) AND (actual_usd IS NULL OR actual_usd >= 0)");

                            t.HasCheckConstraint("CK_dqa_outcome", "((state = 'prepared' AND dispatched_at_utc IS NULL AND settled_at_utc IS NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state IN ('dispatching', 'unknown') AND dispatched_at_utc IS NOT NULL AND settled_at_utc IS NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state = 'cancelled' AND dispatched_at_utc IS NULL AND settled_at_utc IS NOT NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state = 'settled' AND dispatched_at_utc IS NOT NULL AND settled_at_utc IS NOT NULL))");

                            t.HasCheckConstraint("CK_dqa_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");

                            t.HasCheckConstraint("CK_dqa_shape", "((request_kind = 'input_count' AND attempt_number = 1 AND count_attempt_id IS NULL AND reserved_input_tokens = 0 AND reserved_output_tokens = 0 AND reserved_usd = 0) OR (request_kind = 'generation' AND attempt_number BETWEEN 1 AND 2 AND count_attempt_id IS NOT NULL AND counted_input_tokens IS NOT NULL AND counted_input_tokens BETWEEN 1 AND 16384 AND reserved_input_tokens = counted_input_tokens AND reserved_output_tokens BETWEEN 1 AND 16384))");

                            t.HasCheckConstraint("CK_dqa_state", "state IN ('prepared', 'dispatching', 'settled', 'cancelled', 'unknown')");

                            t.HasCheckConstraint("CK_dqa_times", "(dispatched_at_utc IS NULL OR dispatched_at_utc >= created_at_utc) AND (settled_at_utc IS NULL OR (settled_at_utc >= created_at_utc AND (dispatched_at_utc IS NULL OR settled_at_utc >= dispatched_at_utc)))");

                            t.HasCheckConstraint("CK_dqa_usage", "(state <> 'settled' OR ((request_kind = 'generation' AND actual_input_tokens IS NOT NULL AND actual_output_tokens IS NOT NULL AND actual_reasoning_tokens IS NOT NULL AND actual_usd IS NOT NULL AND actual_input_tokens <= reserved_input_tokens AND actual_output_tokens <= reserved_output_tokens AND actual_reasoning_tokens <= actual_output_tokens AND actual_usd <= reserved_usd) OR (request_kind = 'input_count' AND counted_input_tokens IS NOT NULL AND counted_input_tokens BETWEEN 1 AND 16384 AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NOT NULL AND actual_usd = 0)))");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryCandidate", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("EntryKind")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("entry_kind");

                    b.Property<string>("IdentityProfile")
                        .HasColumnType("text")
                        .HasColumnName("identity_profile");

                    b.Property<string>("LastFailureCode")
                        .HasColumnType("text")
                        .HasColumnName("last_failure_code");

                    b.Property<string>("Lemma")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("lemma");

                    b.Property<Guid>("OperationId")
                        .HasColumnType("uuid")
                        .HasColumnName("operation_id");

                    b.Property<int>("Ordinal")
                        .HasColumnType("integer")
                        .HasColumnName("ordinal");

                    b.Property<string>("PageCandidateReference")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("page_candidate_reference");

                    b.Property<Guid>("PageId")
                        .HasColumnType("uuid")
                        .HasColumnName("page_id");

                    b.Property<string>("PartOfSpeechCode")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("part_of_speech_code");

                    b.Property<string>("State")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("state");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<string>("VariantCode")
                        .HasColumnType("text")
                        .HasColumnName("variant_code");

                    b.Property<Guid?>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.HasKey("Id");

                    b.HasAlternateKey("OperationId", "Id")
                        .HasName("UX_dqc_scope");

                    b.HasIndex("OperationId", "Ordinal")
                        .IsUnique()
                        .HasDatabaseName("UX_dqc_ordinal");

                    b.HasIndex("OperationId", "WordLexemeId")
                        .IsUnique()
                        .HasDatabaseName("UX_dqc_owner")
                        .HasFilter("word_lexeme_id IS NOT NULL");

                    b.HasIndex("PageId", "PageCandidateReference")
                        .IsUnique()
                        .HasDatabaseName("UX_dqc_page_ref");

                    b.HasIndex("State", "OperationId", "Ordinal")
                        .HasDatabaseName("IX_dqc_pending");

                    b.HasIndex("OperationId", "Lemma", "PartOfSpeechCode", "EntryKind")
                        .IsUnique()
                        .HasDatabaseName("UX_dqc_other_identity")
                        .HasFilter("part_of_speech_code<>'verb'");

                    b.HasIndex("OperationId", "Lemma", "PartOfSpeechCode", "EntryKind", "IdentityProfile", "VariantCode")
                        .IsUnique()
                        .HasDatabaseName("UX_dqc_verb_identity")
                        .HasFilter("part_of_speech_code='verb'");

                    b.ToTable("dictionary_query_candidates", null, t =>
                        {
                            t.HasCheckConstraint("CK_dqc_identity", "((part_of_speech_code = 'verb' AND identity_profile IS NOT NULL AND identity_profile = 'de-verb-lexical-identity-v1' AND variant_code IS NOT NULL AND variant_code IN ('simple', 'separable_prefix_stress', 'inseparable_stem_stress')) OR (part_of_speech_code <> 'verb' AND identity_profile IS NULL AND variant_code IS NULL))");

                            t.HasCheckConstraint("CK_dqc_kind", "entry_kind IN ('word', 'phrase', 'expression', 'abbreviation', 'symbol')");

                            t.HasCheckConstraint("CK_dqc_ordinal", "ordinal BETWEEN 1 AND 64");

                            t.HasCheckConstraint("CK_dqc_pos", "part_of_speech_code IN ('adjective', 'adverb', 'interjection', 'numeral', 'pronoun', 'noun', 'verb', 'adposition', 'function_word', 'phrase')");

                            t.HasCheckConstraint("CK_dqc_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");

                            t.HasCheckConstraint("CK_dqc_state", "state IN ('pending', 'working', 'usable', 'unsupported', 'blocked', 'failed') AND (part_of_speech_code = 'verb' OR state = 'unsupported') AND (state <> 'usable' OR word_lexeme_id IS NOT NULL)");

                            t.HasCheckConstraint("CK_dqc_text", "char_length(lemma) BETWEEN 1 AND 256 AND octet_length(lemma) <= 1024 AND page_candidate_reference ~ '^[A-Za-z][A-Za-z0-9_]{0,63}$'");

                            t.HasCheckConstraint("CK_dqc_times", "updated_at_utc >= created_at_utc");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryJob", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<Guid?>("CandidateId")
                        .HasColumnType("uuid")
                        .HasColumnName("candidate_id");

                    b.Property<DateTime?>("CompletedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("completed_at_utc");

                    b.Property<string>("ContextJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("context_json");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<DateTime?>("DeadlineAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("deadline_at_utc");

                    b.Property<string>("LastFailureCode")
                        .HasColumnType("text")
                        .HasColumnName("last_failure_code");

                    b.Property<DateTime>("NotBeforeUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("not_before_utc");

                    b.Property<Guid>("OperationId")
                        .HasColumnType("uuid")
                        .HasColumnName("operation_id");

                    b.Property<Guid?>("PageId")
                        .HasColumnType("uuid")
                        .HasColumnName("page_id");

                    b.Property<string>("Purpose")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("purpose");

                    b.Property<string>("SchemaVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("schema_version");

                    b.Property<string>("Stage")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("stage");

                    b.Property<DateTime?>("StartedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("started_at_utc");

                    b.Property<string>("State")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("state");

                    b.Property<Guid?>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.Property<Guid?>("WorkItemId")
                        .HasColumnType("uuid")
                        .HasColumnName("work_item_id");

                    b.HasKey("Id");

                    b.HasAlternateKey("OperationId", "Id")
                        .HasName("UX_dqj_scope");

                    b.HasIndex("WorkItemId")
                        .IsUnique()
                        .HasDatabaseName("UX_dqj_work")
                        .HasFilter("work_item_id IS NOT NULL");

                    b.HasIndex("OperationId", "PageId")
                        .IsUnique()
                        .HasDatabaseName("UX_dqj_page")
                        .HasFilter("purpose='discovery'");

                    b.HasIndex("OperationId", "CandidateId", "Stage")
                        .IsUnique()
                        .HasDatabaseName("UX_dqj_core")
                        .HasFilter("purpose='core'");

                    b.HasIndex("OperationId", "WordLexemeId", "Purpose", "Stage")
                        .IsUnique()
                        .HasDatabaseName("UX_dqj_owner_stage")
                        .HasFilter("purpose IN ('assessment','optional')");

                    b.HasIndex("State", "NotBeforeUtc", "CreatedAtUtc", "Id")
                        .HasDatabaseName("IX_dqj_queue");

                    b.ToTable("dictionary_query_jobs", null, t =>
                        {
                            t.HasCheckConstraint("CK_dqj_context", "(context_json IS NULL OR (jsonb_typeof(context_json) = 'object' AND octet_length(context_json::text) <= 262144))");

                            t.HasCheckConstraint("CK_dqj_purpose", "purpose IN ('discovery', 'core', 'assessment', 'optional')");

                            t.HasCheckConstraint("CK_dqj_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");

                            t.HasCheckConstraint("CK_dqj_schema", "(char_length(schema_version) BETWEEN 1 AND 64 AND octet_length(schema_version) = char_length(schema_version))");

                            t.HasCheckConstraint("CK_dqj_shape", "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')))");

                            t.HasCheckConstraint("CK_dqj_state", "state IN ('pending', 'in_progress', 'waiting_external', 'completed', 'failed', 'cancelled') AND (state <> 'in_progress' OR (work_item_id IS NOT NULL AND context_json IS NOT NULL AND started_at_utc IS NOT NULL AND deadline_at_utc IS NOT NULL))");

                            t.HasCheckConstraint("CK_dqj_terminal", "((state IN ('completed', 'failed', 'cancelled') AND completed_at_utc IS NOT NULL) OR (state IN ('pending', 'in_progress', 'waiting_external') AND completed_at_utc IS NULL)) AND (state <> 'waiting_external' OR work_item_id IS NULL)");

                            t.HasCheckConstraint("CK_dqj_times", "not_before_utc >= created_at_utc AND ((started_at_utc IS NULL AND deadline_at_utc IS NULL) OR (started_at_utc IS NOT NULL AND deadline_at_utc IS NOT NULL AND created_at_utc <= started_at_utc AND started_at_utc < deadline_at_utc)) AND (completed_at_utc IS NULL OR (completed_at_utc >= created_at_utc AND (started_at_utc IS NULL OR completed_at_utc >= started_at_utc)))");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryOperation", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<Guid>("AllocationId")
                        .HasColumnType("uuid")
                        .HasColumnName("allocation_id");

                    b.Property<DateTime?>("ClosedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("closed_at_utc");

                    b.Property<string>("ContextJson")
                        .IsRequired()
                        .HasColumnType("jsonb")
                        .HasColumnName("context_json");

                    b.Property<string>("ContractVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("contract_version");

                    b.Property<DateTime?>("CoreCompletedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("core_completed_at_utc");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<DateTime?>("DiscoveryCompletedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("discovery_completed_at_utc");

                    b.Property<string>("DiscoveryState")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("discovery_state");

                    b.Property<string>("ExecutionState")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("execution_state");

                    b.Property<DateTime>("ExpiresAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("expires_at_utc");

                    b.Property<DateTime?>("FirstUsableAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("first_usable_at_utc");

                    b.Property<string>("LastFailureCode")
                        .HasColumnType("text")
                        .HasColumnName("last_failure_code");

                    b.Property<int>("LastResultOrdinal")
                        .HasColumnType("integer")
                        .HasColumnName("last_result_ordinal");

                    b.Property<Guid>("LearningLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("learning_language_id");

                    b.Property<string>("LimitsVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("limits_version");

                    b.Property<DateTime?>("NextDiscoveryReviewAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("next_discovery_review_at_utc");

                    b.Property<int>("NextPageNumber")
                        .HasColumnType("integer")
                        .HasColumnName("next_page_number");

                    b.Property<string>("NormalizedQueryText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_query_text");

                    b.Property<DateTime?>("OptionalCompletedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("optional_completed_at_utc");

                    b.Property<DateTime?>("OptionalDeadlineAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("optional_deadline_at_utc");

                    b.Property<DateTime?>("OptionalRequestedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("optional_requested_at_utc");

                    b.Property<string>("ProfileVersion")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("profile_version");

                    b.Property<Guid>("QueryLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("query_language_id");

                    b.Property<Guid>("ReferenceLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("reference_language_id");

                    b.Property<DateTime>("RequestedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("requested_at_utc");

                    b.Property<long>("ResultRevision")
                        .HasColumnType("bigint")
                        .HasColumnName("result_revision");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("AllocationId", "ExecutionState")
                        .HasDatabaseName("IX_dqo_allocation");

                    b.HasIndex("ExecutionState", "CreatedAtUtc", "Id")
                        .HasDatabaseName("IX_dqo_scheduler");

                    b.HasIndex("NormalizedQueryText", "QueryLanguageId", "LearningLanguageId", "ReferenceLanguageId", "ProfileVersion", "ContractVersion", "CreatedAtUtc")
                        .HasDatabaseName("IX_dqo_reuse");

                    b.HasIndex("NormalizedQueryText", "QueryLanguageId", "LearningLanguageId", "ReferenceLanguageId", "ProfileVersion", "ContractVersion", "LimitsVersion")
                        .IsUnique()
                        .HasDatabaseName("UX_dqo_active_query")
                        .HasFilter("execution_state IN ('queued','running','suspended')");

                    b.ToTable("dictionary_query_operations", null, t =>
                        {
                            t.HasCheckConstraint("CK_dqo_bounds", "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version IN ('lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4') AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");

                            t.HasCheckConstraint("CK_dqo_context", "jsonb_typeof(context_json) = 'object' AND octet_length(context_json::text) <= 131072");

                            t.HasCheckConstraint("CK_dqo_identity", "char_length(normalized_query_text) BETWEEN 1 AND 256 AND octet_length(normalized_query_text) <= 1024");

                            t.HasCheckConstraint("CK_dqo_languages", "learning_language_id <> reference_language_id AND query_language_id IN (learning_language_id, reference_language_id)");

                            t.HasCheckConstraint("CK_dqo_optional", "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + CASE WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r4' THEN interval '2400 seconds' WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r3' THEN interval '600 seconds' ELSE interval '180 seconds' END, expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");

                            t.HasCheckConstraint("CK_dqo_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");

                            t.HasCheckConstraint("CK_dqo_review", "(next_discovery_review_at_utc IS NULL OR (discovery_state = 'exhausted' AND discovery_completed_at_utc IS NOT NULL AND core_completed_at_utc IS NOT NULL AND first_usable_at_utc IS NOT NULL AND next_discovery_review_at_utc > discovery_completed_at_utc AND next_discovery_review_at_utc > core_completed_at_utc AND next_discovery_review_at_utc > first_usable_at_utc))");

                            t.HasCheckConstraint("CK_dqo_states", "execution_state IN ('queued', 'running', 'closed', 'suspended') AND discovery_state IN ('not_requested', 'pending', 'running', 'exhausted', 'uncertain', 'limited', 'failed', 'blocked')");

                            t.HasCheckConstraint("CK_dqo_terminal", "((execution_state IN ('closed', 'suspended') AND closed_at_utc IS NOT NULL) OR (execution_state IN ('queued', 'running') AND closed_at_utc IS NULL))");

                            t.HasCheckConstraint("CK_dqo_times", "requested_at_utc <= created_at_utc AND created_at_utc <= updated_at_utc AND expires_at_utc = requested_at_utc + CASE WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r4' THEN interval '4800 seconds' ELSE interval '900 seconds' END AND (first_usable_at_utc IS NULL OR (first_usable_at_utc >= created_at_utc AND first_usable_at_utc <= expires_at_utc)) AND (discovery_completed_at_utc IS NULL OR (discovery_completed_at_utc >= created_at_utc AND discovery_completed_at_utc <= expires_at_utc)) AND (core_completed_at_utc IS NULL OR (core_completed_at_utc >= created_at_utc AND core_completed_at_utc <= expires_at_utc)) AND (closed_at_utc IS NULL OR (closed_at_utc >= created_at_utc AND closed_at_utc <= updated_at_utc))");

                            t.HasCheckConstraint("CK_dqo_versions", "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4')");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryPage", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<int>("CandidateCount")
                        .HasColumnType("integer")
                        .HasColumnName("candidate_count");

                    b.Property<DateTime?>("CommittedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("committed_at_utc");

                    b.Property<string>("Continuation")
                        .HasColumnType("text")
                        .HasColumnName("continuation");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<int>("DuplicateCount")
                        .HasColumnType("integer")
                        .HasColumnName("duplicate_count");

                    b.Property<string>("LastFailureCode")
                        .HasColumnType("text")
                        .HasColumnName("last_failure_code");

                    b.Property<Guid>("OperationId")
                        .HasColumnType("uuid")
                        .HasColumnName("operation_id");

                    b.Property<int>("PageNumber")
                        .HasColumnType("integer")
                        .HasColumnName("page_number");

                    b.Property<string>("PageReference")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("page_reference");

                    b.Property<Guid?>("ProviderSourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("provider_source_id");

                    b.Property<string>("State")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("state");

                    b.HasKey("Id");

                    b.HasAlternateKey("OperationId", "Id")
                        .HasName("UX_dqp_scope");

                    b.HasIndex("OperationId", "PageNumber")
                        .IsUnique()
                        .HasDatabaseName("UX_dqp_sequence");

                    b.ToTable("dictionary_query_pages", null, t =>
                        {
                            t.HasCheckConstraint("CK_dqp_commit", "((state = 'committed' AND committed_at_utc IS NOT NULL AND committed_at_utc >= created_at_utc AND continuation IS NOT NULL AND continuation IN ('more', 'exhausted') AND (candidate_count > 0 OR continuation = 'exhausted')) OR (state <> 'committed' AND committed_at_utc IS NULL AND continuation IS NULL))");

                            t.HasCheckConstraint("CK_dqp_count", "candidate_count >= 0 AND duplicate_count >= 0 AND candidate_count + duplicate_count <= 4 AND (state <> 'committed' OR ((continuation = 'more' AND candidate_count = 4 AND duplicate_count = 0) OR (continuation = 'exhausted' AND (candidate_count > 0 OR duplicate_count = 0))))");

                            t.HasCheckConstraint("CK_dqp_page", "page_number BETWEEN 1 AND 16 AND page_reference = 'page_' || page_number::text");

                            t.HasCheckConstraint("CK_dqp_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");

                            t.HasCheckConstraint("CK_dqp_state", "state IN ('pending', 'running', 'committed', 'failed')");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryResult", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<Guid>("OperationId")
                        .HasColumnType("uuid")
                        .HasColumnName("operation_id");

                    b.Property<int>("Ordinal")
                        .HasColumnType("integer")
                        .HasColumnName("ordinal");

                    b.Property<long>("VisibleRevision")
                        .HasColumnType("bigint")
                        .HasColumnName("visible_revision");

                    b.Property<Guid>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.HasKey("Id");

                    b.HasIndex("OperationId", "Ordinal")
                        .IsUnique()
                        .HasDatabaseName("UX_dqr_ordinal");

                    b.HasIndex("OperationId", "WordLexemeId")
                        .IsUnique()
                        .HasDatabaseName("UX_dqr_owner");

                    b.HasIndex("OperationId", "VisibleRevision", "Ordinal")
                        .HasDatabaseName("IX_dqr_watermark");

                    b.ToTable("dictionary_query_results", null, t =>
                        {
                            t.HasCheckConstraint("CK_dqr_bounds", "ordinal BETWEEN 1 AND 4096 AND visible_revision > 0");
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionarySource", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("Attribution")
                        .HasColumnType("text")
                        .HasColumnName("attribution");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("kind");

                    b.Property<string>("LicenseName")
                        .HasColumnType("text")
                        .HasColumnName("license_name");

                    b.Property<string>("LicenseUrl")
                        .HasColumnType("text")
                        .HasColumnName("license_url");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("name");

                    b.Property<string>("Notes")
                        .HasColumnType("text")
                        .HasColumnName("notes");

                    b.Property<string>("SourceUrl")
                        .HasColumnType("text")
                        .HasColumnName("source_url");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<string>("Version")
                        .HasColumnType("text")
                        .HasColumnName("version");

                    b.HasKey("Id");

                    b.HasIndex("Name", "Version")
                        .IsUnique();

                    b.ToTable("dictionary_sources", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.ExampleSentence", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("DifficultyLevel")
                        .HasColumnType("text")
                        .HasColumnName("difficulty_level");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<string>("FeaturesJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("features_json");

                    b.Property<string>("NormalizedSourceSentence")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_source_sentence");

                    b.Property<string>("NormalizedTranslatedSentence")
                        .HasColumnType("text")
                        .HasColumnName("normalized_translated_sentence");

                    b.Property<string>("Note")
                        .HasColumnType("text")
                        .HasColumnName("note");

                    b.Property<Guid?>("SenseId")
                        .HasColumnType("uuid")
                        .HasColumnName("sense_id");

                    b.Property<Guid?>("SenseTranslationId")
                        .HasColumnType("uuid")
                        .HasColumnName("sense_translation_id");

                    b.Property<Guid?>("SourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_id");

                    b.Property<Guid>("SourceLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_language_id");

                    b.Property<string>("SourceSentence")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("source_sentence");

                    b.Property<Guid?>("TargetLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_language_id");

                    b.Property<string>("TranslatedSentence")
                        .HasColumnType("text")
                        .HasColumnName("translated_sentence");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<Guid>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.HasKey("Id");

                    b.HasIndex("SenseTranslationId");

                    b.HasIndex("WordLexemeId", "DisplayOrder");

                    b.HasIndex("SenseId", "NormalizedSourceSentence", "TargetLanguageId");

                    b.ToTable("example_sentences", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.LexicalRelation", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<string>("FeaturesJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("features_json");

                    b.Property<string>("NormalizedTargetText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_target_text");

                    b.Property<string>("RelationType")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("relation_type");

                    b.Property<string>("ResolutionStatus")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("resolution_status");

                    b.Property<Guid?>("SourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_id");

                    b.Property<Guid?>("SourceSenseId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_sense_id");

                    b.Property<Guid>("SourceWordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_word_lexeme_id");

                    b.Property<Guid>("TargetLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_language_id");

                    b.Property<string>("TargetSearchText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("target_search_text");

                    b.Property<Guid?>("TargetSenseId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_sense_id");

                    b.Property<string>("TargetText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("target_text");

                    b.Property<Guid?>("TargetWordId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_word_id");

                    b.Property<Guid?>("TargetWordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_word_lexeme_id");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("ResolutionStatus");

                    b.HasIndex("TargetWordId");

                    b.HasIndex("TargetWordLexemeId");

                    b.HasIndex("SourceSenseId", "RelationType");

                    b.HasIndex("SourceWordLexemeId", "RelationType");

                    b.HasIndex("TargetLanguageId", "TargetSearchText");

                    b.ToTable("lexical_relations", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.PartOfSpeech", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("code");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("name");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer")
                        .HasColumnName("sort_order");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("Code")
                        .IsUnique();

                    b.ToTable("parts_of_speech", (string)null);

                    b.HasData(
                        new
                        {
                            Id = new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3"),
                            Code = "adjective",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Adjective",
                            SortOrder = 1,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4"),
                            Code = "adverb",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Adverb",
                            SortOrder = 2,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"),
                            Code = "interjection",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Interjection",
                            SortOrder = 3,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2"),
                            Code = "numeral",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Numeral",
                            SortOrder = 4,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3"),
                            Code = "pronoun",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Pronoun",
                            SortOrder = 5,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1"),
                            Code = "noun",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Noun",
                            SortOrder = 6,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2"),
                            Code = "verb",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Verb",
                            SortOrder = 7,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb4"),
                            Code = "adposition",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Adposition",
                            SortOrder = 8,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb5"),
                            Code = "function_word",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Function word",
                            SortOrder = 9,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb6"),
                            Code = "phrase",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            Name = "Phrase",
                            SortOrder = 10,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.Pronunciation", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("Accent")
                        .HasColumnType("text")
                        .HasColumnName("accent");

                    b.Property<string>("AudioFormat")
                        .HasColumnType("text")
                        .HasColumnName("audio_format");

                    b.Property<string>("AudioUrl")
                        .HasColumnType("text")
                        .HasColumnName("audio_url");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("FeaturesJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("features_json");

                    b.Property<string>("Ipa")
                        .HasColumnType("text")
                        .HasColumnName("ipa");

                    b.Property<Guid>("LanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("language_id");

                    b.Property<string>("NormalizedText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_text");

                    b.Property<string>("Region")
                        .HasColumnType("text")
                        .HasColumnName("region");

                    b.Property<Guid?>("SourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_id");

                    b.Property<string>("Text")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("text");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<Guid?>("WordFormId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_form_id");

                    b.Property<Guid>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.HasKey("Id");

                    b.HasIndex("WordFormId");

                    b.HasIndex("LanguageId", "NormalizedText");

                    b.HasIndex("WordLexemeId", "NormalizedText", "Ipa");

                    b.ToTable("pronunciations", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.SenseTranslation", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<string>("FeaturesJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("features_json");

                    b.Property<string>("NormalizedTranslationText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_translation_text");

                    b.Property<string>("RegisterLabel")
                        .HasColumnType("text")
                        .HasColumnName("register_label");

                    b.Property<string>("SearchTranslationText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("search_translation_text");

                    b.Property<Guid>("SenseId")
                        .HasColumnType("uuid")
                        .HasColumnName("sense_id");

                    b.Property<Guid?>("SourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_id");

                    b.Property<Guid>("TargetLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_language_id");

                    b.Property<Guid?>("TargetWordId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_word_id");

                    b.Property<Guid?>("TargetWordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_word_lexeme_id");

                    b.Property<string>("TranslationText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("translation_text");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<string>("UsageNote")
                        .HasColumnType("text")
                        .HasColumnName("usage_note");

                    b.HasKey("Id");

                    b.HasIndex("TargetWordId");

                    b.HasIndex("TargetWordLexemeId");

                    b.HasIndex("TargetLanguageId", "SearchTranslationText");

                    b.HasIndex("SenseId", "TargetLanguageId", "NormalizedTranslationText")
                        .IsUnique();

                    b.ToTable("sense_translations", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.Word", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<Guid>("LanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("language_id");

                    b.Property<string>("NormalizedText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_text");

                    b.Property<string>("SearchText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("search_text");

                    b.Property<string>("SortText")
                        .HasColumnType("text")
                        .HasColumnName("sort_text");

                    b.Property<string>("Text")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("text");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("LanguageId", "NormalizedText")
                        .IsUnique();

                    b.HasIndex("LanguageId", "SearchText");

                    b.HasIndex("LanguageId", "SortText");

                    b.ToTable("words", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordForm", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("Degree")
                        .HasColumnType("text")
                        .HasColumnName("degree");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<string>("FeaturesJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("features_json");

                    b.Property<string>("FormText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("form_text");

                    b.Property<string>("FormType")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("form_type");

                    b.Property<string>("GrammarNote")
                        .HasColumnType("text")
                        .HasColumnName("grammar_note");

                    b.Property<string>("GrammaticalCase")
                        .HasColumnType("text")
                        .HasColumnName("grammatical_case");

                    b.Property<string>("GrammaticalGender")
                        .HasColumnType("text")
                        .HasColumnName("grammatical_gender");

                    b.Property<string>("GrammaticalNumber")
                        .HasColumnType("text")
                        .HasColumnName("grammatical_number");

                    b.Property<string>("GrammaticalPerson")
                        .HasColumnType("text")
                        .HasColumnName("grammatical_person");

                    b.Property<string>("Mood")
                        .HasColumnType("text")
                        .HasColumnName("mood");

                    b.Property<string>("NormalizedFormText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("normalized_form_text");

                    b.Property<string>("SearchText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("search_text");

                    b.Property<Guid?>("SourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_id");

                    b.Property<string>("Tense")
                        .HasColumnType("text")
                        .HasColumnName("tense");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<Guid>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.HasKey("Id");

                    b.HasIndex("SearchText");

                    b.HasIndex("WordLexemeId", "DisplayOrder");

                    b.HasIndex("WordLexemeId", "FormType", "NormalizedFormText");

                    b.ToTable("word_forms", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordGrammarProfile", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("Article")
                        .HasColumnType("text")
                        .HasColumnName("article");

                    b.Property<string>("ConjugationClass")
                        .HasColumnType("text")
                        .HasColumnName("conjugation_class");

                    b.Property<string>("CoverageStatus")
                        .HasColumnType("text")
                        .HasColumnName("coverage_status");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("FeaturesJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("features_json");

                    b.Property<string>("GrammaticalGender")
                        .HasColumnType("text")
                        .HasColumnName("grammatical_gender");

                    b.Property<bool?>("IsIrregular")
                        .HasColumnType("boolean")
                        .HasColumnName("is_irregular");

                    b.Property<bool?>("IsReflexive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_reflexive");

                    b.Property<bool?>("IsSeparable")
                        .HasColumnType("boolean")
                        .HasColumnName("is_separable");

                    b.Property<string>("Notes")
                        .HasColumnType("text")
                        .HasColumnName("notes");

                    b.Property<string>("PrimaryAuxiliaryVerb")
                        .HasColumnType("text")
                        .HasColumnName("primary_auxiliary_verb");

                    b.Property<string>("ProfileType")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("profile_type");

                    b.Property<Guid?>("SourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_id");

                    b.Property<string>("Transitivity")
                        .HasColumnType("text")
                        .HasColumnName("transitivity");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<Guid>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.HasKey("Id");

                    b.HasIndex("WordLexemeId", "CoverageStatus");

                    b.HasIndex("WordLexemeId", "ProfileType")
                        .IsUnique();

                    b.ToTable("word_grammar_profiles", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordLexeme", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CoverageStatus")
                        .HasColumnType("text")
                        .HasColumnName("coverage_status");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<string>("EntryKind")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("entry_kind");

                    b.Property<string>("FeaturesJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("features_json");

                    b.Property<string>("LexemeKey")
                        .HasColumnType("text")
                        .HasColumnName("lexeme_key");

                    b.Property<Guid?>("PartOfSpeechId")
                        .HasColumnType("uuid")
                        .HasColumnName("part_of_speech_id");

                    b.Property<Guid?>("SourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_id");

                    b.Property<string>("SourceUrl")
                        .HasColumnType("text")
                        .HasColumnName("source_url");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<Guid>("WordId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_id");

                    b.HasKey("Id");

                    b.HasIndex("LexemeKey")
                        .IsUnique();

                    b.HasIndex("WordId", "DisplayOrder");

                    b.HasIndex("WordId", "PartOfSpeechId", "EntryKind");

                    b.ToTable("word_lexemes", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordSense", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<Guid?>("DefinitionLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("definition_language_id");

                    b.Property<string>("DefinitionText")
                        .HasColumnType("text")
                        .HasColumnName("definition_text");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<string>("DomainLabel")
                        .HasColumnType("text")
                        .HasColumnName("domain_label");

                    b.Property<string>("FeaturesJson")
                        .HasColumnType("jsonb")
                        .HasColumnName("features_json");

                    b.Property<string>("NormalizedDefinitionText")
                        .HasColumnType("text")
                        .HasColumnName("normalized_definition_text");

                    b.Property<string>("RegisterLabel")
                        .HasColumnType("text")
                        .HasColumnName("register_label");

                    b.Property<string>("SenseKey")
                        .HasColumnType("text")
                        .HasColumnName("sense_key");

                    b.Property<Guid?>("SourceId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_id");

                    b.Property<string>("SourceUrl")
                        .HasColumnType("text")
                        .HasColumnName("source_url");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<string>("UsageNote")
                        .HasColumnType("text")
                        .HasColumnName("usage_note");

                    b.Property<Guid>("WordLexemeId")
                        .HasColumnType("uuid")
                        .HasColumnName("word_lexeme_id");

                    b.HasKey("Id");

                    b.HasIndex("SenseKey")
                        .IsUnique();

                    b.HasIndex("WordLexemeId", "DisplayOrder");

                    b.ToTable("word_senses", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Languages.Language", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("code");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("name");

                    b.Property<string>("NativeName")
                        .HasColumnType("text")
                        .HasColumnName("native_name");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer")
                        .HasColumnName("sort_order");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("Code")
                        .IsUnique();

                    b.ToTable("languages", (string)null);

                    b.HasData(
                        new
                        {
                            Id = new Guid("11111111-1111-1111-1111-111111111111"),
                            Code = "en",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            IsActive = true,
                            Name = "English",
                            NativeName = "English",
                            SortOrder = 1,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        },
                        new
                        {
                            Id = new Guid("22222222-2222-2222-2222-222222222222"),
                            Code = "de",
                            CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc),
                            IsActive = true,
                            Name = "German",
                            NativeName = "Deutsch",
                            SortOrder = 2,
                            UpdatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc)
                        });
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Languages.UserLanguagePair", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<Guid>("SourceLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("source_language_id");

                    b.Property<Guid>("TargetLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("target_language_id");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uuid")
                        .HasColumnName("user_id");

                    b.HasKey("Id");

                    b.HasIndex("UserId", "SourceLanguageId", "TargetLanguageId")
                        .IsUnique();

                    b.ToTable("user_language_pairs", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Learning.UserMeaning", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("AddedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("added_at_utc");

                    b.Property<int>("CorrectCount")
                        .HasColumnType("integer")
                        .HasColumnName("correct_count");

                    b.Property<int>("IncorrectCount")
                        .HasColumnType("integer")
                        .HasColumnName("incorrect_count");

                    b.Property<Guid>("LanguagePairId")
                        .HasColumnType("uuid")
                        .HasColumnName("language_pair_id");

                    b.Property<DateTime?>("LastReviewedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("last_reviewed_at_utc");

                    b.Property<string>("LearningStatus")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("learning_status");

                    b.Property<DateTime?>("NextReviewAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("next_review_at_utc");

                    b.Property<int>("ReviewCount")
                        .HasColumnType("integer")
                        .HasColumnName("review_count");

                    b.Property<Guid>("SenseTranslationId")
                        .HasColumnType("uuid")
                        .HasColumnName("sense_translation_id");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("LanguagePairId", "SenseTranslationId")
                        .IsUnique();

                    b.ToTable("user_meanings", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Users.User", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at_utc");

                    b.Property<string>("DisplayName")
                        .HasColumnType("text")
                        .HasColumnName("display_name");

                    b.Property<string>("Email")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("email");

                    b.Property<string>("FirebaseUid")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("firebase_uid");

                    b.Property<bool>("IsEmailVerified")
                        .HasColumnType("boolean")
                        .HasColumnName("is_email_verified");

                    b.Property<DateTime?>("LastLoginAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("last_login_at_utc");

                    b.Property<string>("PhotoUrl")
                        .HasColumnType("text")
                        .HasColumnName("photo_url");

                    b.Property<Guid?>("PreferredSourceLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("preferred_source_language_id");

                    b.Property<Guid?>("PreferredTargetLanguageId")
                        .HasColumnType("uuid")
                        .HasColumnName("preferred_target_language_id");

                    b.Property<string>("Role")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("role");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("updated_at_utc");

                    b.HasKey("Id");

                    b.HasIndex("Email")
                        .IsUnique();

                    b.HasIndex("FirebaseUid")
                        .IsUnique();

                    b.ToTable("users", (string)null);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Collections.Collection", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.UserLanguagePair", null)
                        .WithMany()
                        .HasForeignKey("LanguagePairId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Collections.CollectionItem", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Collections.Collection", null)
                        .WithMany()
                        .HasForeignKey("CollectionId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Learning.UserMeaning", null)
                        .WithMany()
                        .HasForeignKey("UserMeaningId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Collections.CollectionTag", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Collections.Collection", null)
                        .WithMany("CollectionTags")
                        .HasForeignKey("CollectionId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryAiWorkItem", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryComponentState", "ComponentState")
                        .WithMany()
                        .HasForeignKey("ComponentStateId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("LearningLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("ProviderSourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("QueryLanguageId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("ReferenceLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.Navigation("ComponentState");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryComponentState", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("LastReviewSourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("ReferenceLanguageId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", "WordLexeme")
                        .WithMany("ComponentStates")
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordSense", "WordSense")
                        .WithMany()
                        .HasForeignKey("WordSenseId")
                        .OnDelete(DeleteBehavior.Cascade);

                    b.Navigation("WordLexeme");

                    b.Navigation("WordSense");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryCorrectionProposal", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("ReferenceLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dictionary_correction_proposals_reference_language");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", null)
                        .WithMany()
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dictionary_correction_proposals_lexeme");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryCorrectionProposalRevision", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryAiWorkItem", null)
                        .WithMany()
                        .HasForeignKey("OriginWorkItemId")
                        .OnDelete(DeleteBehavior.SetNull)
                        .HasConstraintName("FK_dictionary_correction_revisions_work");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryCorrectionProposal", "Proposal")
                        .WithMany("Revisions")
                        .HasForeignKey("ProposalId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dictionary_correction_revisions_proposal");

                    b.Navigation("Proposal");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryAttempt", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryAttempt", null)
                        .WithMany()
                        .HasForeignKey("CountAttemptId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_dq_attempts_2");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryJob", null)
                        .WithMany()
                        .HasForeignKey("OperationId", "JobId")
                        .HasPrincipalKey("OperationId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_attempts_1");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryCandidate", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryOperation", null)
                        .WithMany()
                        .HasForeignKey("OperationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_candidates_1");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", null)
                        .WithMany()
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_dq_candidates_3");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryPage", null)
                        .WithMany()
                        .HasForeignKey("OperationId", "PageId")
                        .HasPrincipalKey("OperationId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_candidates_2");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryJob", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryOperation", null)
                        .WithMany()
                        .HasForeignKey("OperationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_jobs_1");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", null)
                        .WithMany()
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_dq_jobs_4");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryAiWorkItem", null)
                        .WithMany()
                        .HasForeignKey("WorkItemId")
                        .OnDelete(DeleteBehavior.SetNull)
                        .HasConstraintName("FK_dq_jobs_5");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryCandidate", null)
                        .WithMany()
                        .HasForeignKey("OperationId", "CandidateId")
                        .HasPrincipalKey("OperationId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_dq_jobs_3");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryPage", null)
                        .WithMany()
                        .HasForeignKey("OperationId", "PageId")
                        .HasPrincipalKey("OperationId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_dq_jobs_2");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryOperation", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("LearningLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_operations_2");

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("QueryLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_operations_1");

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("ReferenceLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_operations_3");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryPage", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryOperation", null)
                        .WithMany()
                        .HasForeignKey("OperationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_pages_1");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("ProviderSourceId")
                        .OnDelete(DeleteBehavior.SetNull)
                        .HasConstraintName("FK_dq_pages_2");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryQueryResult", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionaryQueryOperation", null)
                        .WithMany()
                        .HasForeignKey("OperationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_results_1");

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", null)
                        .WithMany()
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_dq_results_2");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.ExampleSentence", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordSense", null)
                        .WithMany()
                        .HasForeignKey("SenseId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.SenseTranslation", null)
                        .WithMany()
                        .HasForeignKey("SenseTranslationId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("SourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("SourceLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("TargetLanguageId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", "WordLexeme")
                        .WithMany("ExampleSentences")
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("WordLexeme");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.LexicalRelation", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("SourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordSense", null)
                        .WithMany()
                        .HasForeignKey("SourceSenseId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", "SourceWordLexeme")
                        .WithMany("LexicalRelations")
                        .HasForeignKey("SourceWordLexemeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("TargetLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordSense", null)
                        .WithMany()
                        .HasForeignKey("TargetSenseId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.Word", null)
                        .WithMany()
                        .HasForeignKey("TargetWordId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", null)
                        .WithMany()
                        .HasForeignKey("TargetWordLexemeId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.Navigation("SourceWordLexeme");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.Pronunciation", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("LanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("SourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordForm", null)
                        .WithMany()
                        .HasForeignKey("WordFormId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", "WordLexeme")
                        .WithMany("Pronunciations")
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("WordLexeme");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.SenseTranslation", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordSense", "Sense")
                        .WithMany("Translations")
                        .HasForeignKey("SenseId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("SourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("TargetLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.Word", null)
                        .WithMany()
                        .HasForeignKey("TargetWordId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", null)
                        .WithMany()
                        .HasForeignKey("TargetWordLexemeId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.Navigation("Sense");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.Word", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("LanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordForm", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("SourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", "WordLexeme")
                        .WithMany("Forms")
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("WordLexeme");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordGrammarProfile", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("SourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", "WordLexeme")
                        .WithMany("GrammarProfiles")
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("WordLexeme");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordLexeme", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Dictionary.PartOfSpeech", null)
                        .WithMany()
                        .HasForeignKey("PartOfSpeechId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("SourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.Word", "Word")
                        .WithMany("Lexemes")
                        .HasForeignKey("WordId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("Word");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordSense", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("DefinitionLanguageId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.DictionarySource", null)
                        .WithMany()
                        .HasForeignKey("SourceId")
                        .OnDelete(DeleteBehavior.SetNull);

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.WordLexeme", "WordLexeme")
                        .WithMany("Senses")
                        .HasForeignKey("WordLexemeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.Navigation("WordLexeme");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Languages.UserLanguagePair", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("SourceLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("TargetLanguageId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Users.User", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Learning.UserMeaning", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.UserLanguagePair", null)
                        .WithMany()
                        .HasForeignKey("LanguagePairId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("LexiLoop.Domain.Models.Dictionary.SenseTranslation", null)
                        .WithMany()
                        .HasForeignKey("SenseTranslationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Users.User", b =>
                {
                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("PreferredSourceLanguageId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("LexiLoop.Domain.Models.Languages.Language", null)
                        .WithMany()
                        .HasForeignKey("PreferredTargetLanguageId")
                        .OnDelete(DeleteBehavior.Restrict);
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Collections.Collection", b =>
                {
                    b.Navigation("CollectionTags");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.DictionaryCorrectionProposal", b =>
                {
                    b.Navigation("Revisions");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.Word", b =>
                {
                    b.Navigation("Lexemes");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordLexeme", b =>
                {
                    b.Navigation("ComponentStates");

                    b.Navigation("ExampleSentences");

                    b.Navigation("Forms");

                    b.Navigation("GrammarProfiles");

                    b.Navigation("LexicalRelations");

                    b.Navigation("Pronunciations");

                    b.Navigation("Senses");
                });

            modelBuilder.Entity("LexiLoop.Domain.Models.Dictionary.WordSense", b =>
                {
                    b.Navigation("Translations");
                });
#pragma warning restore 612, 618
        }
    }
}


