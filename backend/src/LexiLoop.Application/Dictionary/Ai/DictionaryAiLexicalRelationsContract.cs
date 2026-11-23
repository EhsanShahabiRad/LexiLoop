using static LexiLoop.Application.Dictionary.Ai.DictionaryAiComponentContractGuard;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiLexicalRelationsContract
{
    public const string SchemaVersion = "lexiloop-ai-lexical-relations-v1";

    private readonly DictionaryAiComponentContractGuard guard;

    public DictionaryAiLexicalRelationsContract(
        DictionaryAiComponentLimits limits,
        IEnumerable<string> supportedLanguageCodes,
        IEnumerable<string> supportedPartOfSpeechCodes)
    {
        guard = new(limits, supportedLanguageCodes, supportedPartOfSpeechCodes);
    }

    public void ValidateRequest(DictionaryAiLexicalRelationsRequest request)
    {
        if (request is null || request.ExistingData is null)
        {
            throw Reject("invalid_request");
        }

        var context = request.ExistingData;
        var references = guard.ValidateContext(request.QueryText, request.QueryLanguage,
            request.LearningLanguage, request.ReferenceLanguage, request.CompletenessProfileVersion, context.Lexeme);
        if (context.Relations is null
            || context.Relations.Count > (long)guard.Limits.MaxSenses * 2 * guard.Limits.MaxRelationsPerAssessment)
        {
            throw Reject("invalid_request");
        }

        var senses = context.Lexeme.Senses.Select(sense => sense.Reference).ToHashSet(StringComparer.Ordinal);
        var counts = new Dictionary<(string Sense, string Type), int>();
        foreach (var relation in context.Relations)
        {
            if (relation is null || !IsReference(relation.Reference) || !references.Add(relation.Reference)
                || relation.SenseRef is null || !senses.Contains(relation.SenseRef)
                || !IsRelationType(relation.RelationType))
            {
                throw Reject("invalid_request");
            }

            ValidateTarget(relation.Target, request.LearningLanguage);
            var key = (relation.SenseRef, relation.RelationType);
            counts.TryGetValue(key, out var count);
            if (count >= guard.Limits.MaxRelationsPerAssessment)
            {
                throw Reject("relation_limit");
            }

            counts[key] = count + 1;
        }
    }

    public DictionaryAiLexicalRelationsResult ReadResponse(
        DictionaryAiLexicalRelationsRequest request,
        string responseJson)
    {
        ValidateRequest(request);
        var result = guard.ReadJson<DictionaryAiLexicalRelationsResult>(responseJson);
        ValidateResult(request, result);
        return result;
    }

    public void ValidateResult(
        DictionaryAiLexicalRelationsRequest request,
        DictionaryAiLexicalRelationsResult result)
    {
        ValidateRequest(request);
        if (result is null || result.SchemaVersion != SchemaVersion || result.Stage != request.Stage
            || result.CorrectionProposals is null)
        {
            throw Reject("invalid_response");
        }

        if (result.Status != "completed")
        {
            ValidateFailure(result.Status, result.ReasonCode, result.Data, result.CorrectionProposals);
            return;
        }

        var context = request.ExistingData;
        var data = result.Data;
        if (result.ReasonCode is not null || data?.Assessments is null
            || data.Assessments.Count != (long)context.Lexeme.Senses.Count * 2)
        {
            throw Reject("incomplete_assessment");
        }

        var senses = context.Lexeme.Senses.Select(sense => sense.Reference).ToHashSet(StringComparer.Ordinal);
        var assessments = new HashSet<(string Sense, string Type)>();
        var accepted = new List<string>();
        foreach (var assessment in data.Assessments)
        {
            if (assessment is null || assessment.SenseRef is null || !senses.Contains(assessment.SenseRef)
                || !IsRelationType(assessment.RelationType)
                || !assessments.Add((assessment.SenseRef, assessment.RelationType))
                || assessment.AssessmentStatus is not ("assessed" or "uncertain")
                || assessment.AcceptedRelationRefs is null || assessment.Additions is null
                || (assessment.AssessmentStatus == "uncertain"
                    && (assessment.AcceptedRelationRefs.Count != 0 || assessment.Additions.Count != 0)))
            {
                throw Reject("invalid_assessment");
            }

            var existing = context.Relations.Where(relation => relation.SenseRef == assessment.SenseRef
                && relation.RelationType == assessment.RelationType).ToArray();
            if ((long)existing.Length + assessment.Additions.Count > guard.Limits.MaxRelationsPerAssessment)
            {
                throw Reject("relation_limit");
            }

            var knownRefs = existing.Select(relation => relation.Reference).ToHashSet(StringComparer.Ordinal);
            if (assessment.AcceptedRelationRefs.Count > knownRefs.Count
                || assessment.AcceptedRelationRefs.Any(reference => reference is null || !knownRefs.Contains(reference)))
            {
                throw Reject("invalid_references");
            }

            accepted.AddRange(assessment.AcceptedRelationRefs);
            var targets = existing.Select(relation => Identity(relation.Target.TargetText)).ToHashSet(StringComparer.Ordinal);
            foreach (var target in assessment.Additions)
            {
                ValidateTarget(target, request.LearningLanguage);
                if (!targets.Add(Identity(target.TargetText)))
                {
                    throw Reject("duplicate_relation");
                }
            }
        }

        guard.ValidateAccounting(context.Relations.Select(relation => relation.Reference).ToHashSet(StringComparer.Ordinal),
            accepted, result.CorrectionProposals, request.LearningLanguage, "relation_mismatch", true);
    }

    private void ValidateTarget(DictionaryAiRelationTarget target, string learningLanguage)
    {
        if (target is null || !guard.IsText(target.TargetText) || target.TargetLanguage != learningLanguage
            || !guard.IsOptionalText(target.UsageNote) || !guard.IsOptionalText(target.RegisterLabel))
        {
            throw Reject("invalid_relation");
        }
    }

    private static bool IsRelationType(string? relationType) => relationType is "synonym" or "antonym";
}
