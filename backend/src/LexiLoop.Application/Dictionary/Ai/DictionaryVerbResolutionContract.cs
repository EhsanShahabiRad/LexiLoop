using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Application.Dictionary.Ai;

public record DictionaryVerbResolutionRequest(string QueryText, string QueryLanguage,
    string LearningLanguage, string ReferenceLanguage, string CompletenessProfileVersion)
{
    public string SchemaVersion => DictionaryLazyContract.ResolutionSchema;
    public string Stage => "query_resolution";
}
public sealed record DictionaryVerbOwnerResolutionRequest(string QueryText, string QueryLanguage,
    string LearningLanguage, string ReferenceLanguage, string CompletenessProfileVersion)
    : DictionaryVerbResolutionRequest(QueryText, QueryLanguage, LearningLanguage, ReferenceLanguage, CompletenessProfileVersion);
public sealed record DictionaryVerbResolutionCandidate(string Reference, string Lemma, string PartOfSpeechCode,
    string EntryKind, string VariantCode, string MatchType, DictionaryAiAtomicForm? MatchedForm);
public sealed record DictionaryVerbResolutionData(string InputKind, IReadOnlyList<DictionaryVerbResolutionCandidate> Candidates);
public sealed record DictionaryVerbResolutionResult(string SchemaVersion, string Stage, string Status,
    DictionaryVerbResolutionData? Data, IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals, string? ReasonCode);

public static partial class DictionaryLazyContract
{
    public const string ResolutionSchema = "lexiloop-ai-verb-resolution-v1";
    public const string ResolutionPolicy = "verb-owner-mapping-v2";
    public const string ResolutionReferencePattern = "^[A-Za-z][A-Za-z0-9_]{0,63}$";

    private static void ValidateResolution(DictionaryVerbResolutionRequest request, DictionaryVerbResolutionData data)
    {
        ResolutionRule(data is not null && data.InputKind is "word" or "phrase_or_expression", "resolution_input_kind");
        ResolutionRule(data.Candidates is { Count: >= 1 and <= 4 }, "resolution_candidate_count");
        var refs = new HashSet<string>(StringComparer.Ordinal);
        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var owner in data.Candidates)
        {
            ResolutionRule(owner is not null && Ref(owner.Reference) && refs.Add(owner.Reference), "resolution_reference");
            if (request is DictionaryVerbOwnerResolutionRequest)
                ResolutionRule(System.Text.RegularExpressions.Regex.IsMatch(owner.Reference, ResolutionReferencePattern),
                    "resolution_reference");
            ResolutionRule(Text(owner.Lemma, 256), "resolution_lemma");
            ResolutionRule(owner.PartOfSpeechCode == "verb", "resolution_pos");
            ResolutionRule(owner.EntryKind is "word" or "phrase" or "expression", "resolution_entry_kind");
            if (!DictionaryAiLexicalIdentity.Variants.Contains(owner.VariantCode))
                throw new DictionaryAiContractException("unsupported_identity", "resolution_variant");
            // One candidate may encode one analysis. Do not lose distinct supported analyses of an equal surface.
            ResolutionRule(identities.Add(DictionaryAiCoreQualityContract.Payload(owner with { Reference = "candidate" })), "resolution_duplicate_analysis");
            ResolutionRule(owner.MatchType == "headword"
                ? owner.MatchedForm is null && Word.NormalizeSearch(owner.Lemma) == Word.NormalizeSearch(request.QueryText)
                : owner.MatchType == "inflected_form" && owner.MatchedForm is not null
                    && owner.MatchedForm.FormText == request.QueryText, "resolution_query_binding");
            if (owner.MatchedForm is { } form)
            {
                // A verified lookup surface may include separated/reflexive particles without asserting grammar.
                if (request is DictionaryVerbOwnerResolutionRequest && form.FormType == "inflected"
                    && form.Mood is null && form.Tense is null && form.Person is null && form.Number is null)
                    continue;
                try
                {
                new DictionaryAiGrammarContract(new(1024,1,1,32,1,1,1,1,MaximumBytes),["de","en"],["verb"])
                    .ValidateReviewedForm(form);
                }
                catch (DictionaryAiContractException exception)
                {
                    throw new DictionaryAiContractException(exception.ReasonCode, "resolution_morphology");
                }
            }
        }
    }

    private static void ResolutionRule([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid, string rule)
    {
        if (!valid) throw new DictionaryAiContractException("invalid_candidate", rule);
    }
}
