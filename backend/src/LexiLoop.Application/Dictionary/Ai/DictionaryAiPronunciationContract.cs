using System.Text;
using static LexiLoop.Application.Dictionary.Ai.DictionaryAiComponentContractGuard;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed class DictionaryAiPronunciationContract
{
    public const string SchemaVersion = "lexiloop-ai-pronunciation-v1";
    public void ValidateReviewedIpa(string ipa)
    {
        if (ipa.Length > 256 || !TryIpaIdentity(ipa, out _)) throw Reject("invalid_pronunciation");
    }

    private const string Diacritics = "\u0303\u0306\u0308\u031a\u031c\u031d\u031e\u031f"
        + "\u0320\u0324\u0325\u0329\u032a\u032c\u032f\u0330\u0334\u0339\u033a\u033b";

    private readonly DictionaryAiComponentContractGuard guard;
    private readonly int maxPronunciations;
    private readonly HashSet<char> ipaLetters;

    public DictionaryAiPronunciationContract(
        DictionaryAiComponentLimits limits,
        int maxPronunciations,
        IEnumerable<char> supportedIpaLetters,
        IEnumerable<string> supportedLanguageCodes,
        IEnumerable<string> supportedPartOfSpeechCodes)
    {
        guard = new(limits, supportedLanguageCodes, supportedPartOfSpeechCodes);
        ArgumentNullException.ThrowIfNull(supportedIpaLetters);
        if (maxPronunciations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPronunciations));
        }

        var letters = supportedIpaLetters.ToArray();
        if (letters.Length == 0 || letters.Any(letter => !char.IsLetter(letter)
            || letter is 'ˈ' or 'ˌ' or 'ː' or 'ˑ'))
        {
            throw new ArgumentException("A trusted phonetic alphabet is required.", nameof(supportedIpaLetters));
        }

        this.maxPronunciations = maxPronunciations;
        ipaLetters = letters.SelectMany(letter => letter.ToString().Normalize(NormalizationForm.FormD))
            .Where(char.IsLetter).ToHashSet();
    }

    public void ValidateRequest(DictionaryAiPronunciationRequest request)
    {
        if (request is null || request.ExistingData is null)
        {
            throw Reject("invalid_request");
        }

        var context = request.ExistingData;
        var references = guard.ValidateContext(request.QueryText, request.QueryLanguage,
            request.LearningLanguage, request.ReferenceLanguage, request.CompletenessProfileVersion, context.Lexeme);
        if (request.LearningLanguage != "de" || context.Lexeme.PartOfSpeechCode != "verb"
            || context.Forms is null || context.Forms.Count > guard.Limits.MaxForms
            || context.Pronunciations is null || context.Pronunciations.Count > maxPronunciations)
        {
            throw Reject("invalid_request");
        }

        foreach (var form in context.Forms)
        {
            if (form is null || !IsReference(form.Reference) || !references.Add(form.Reference)
                || !guard.IsText(form.FormText))
            {
                throw Reject("invalid_request");
            }
        }

        var forms = context.Forms.ToDictionary(form => form.Reference, form => form.FormText, StringComparer.Ordinal);
        foreach (var pronunciation in context.Pronunciations)
        {
            if (pronunciation is null || !IsReference(pronunciation.Reference)
                || !references.Add(pronunciation.Reference) || !guard.IsOptionalText(pronunciation.Ipa)
                || !guard.IsOptionalText(pronunciation.Accent) || !guard.IsOptionalText(pronunciation.Region))
            {
                throw Reject("invalid_request");
            }

            ValidateOwner(pronunciation.FormRef, pronunciation.Text, pronunciation.Language,
                request.LearningLanguage, context.Lexeme.Lemma, forms);
        }
    }

    public DictionaryAiPronunciationResult ReadResponse(
        DictionaryAiPronunciationRequest request,
        string responseJson)
    {
        ValidateRequest(request);
        var result = guard.ReadJson<DictionaryAiPronunciationResult>(responseJson);
        ValidateResult(request, result);
        return result;
    }

    public void ValidateResult(DictionaryAiPronunciationRequest request, DictionaryAiPronunciationResult result) =>
        ValidateResultCore(request, result, false);

    public void ValidateReviewResult(DictionaryAiPronunciationRequest request, DictionaryAiPronunciationResult result) =>
        ValidateResultCore(request, result, true);

    private void ValidateResultCore(DictionaryAiPronunciationRequest request,
        DictionaryAiPronunciationResult result, bool reviewOnly)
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
        if (result.ReasonCode is not null || data is null || data.AcceptedPronunciationRefs is null
            || data.NewPronunciations is null
            || (long)context.Pronunciations.Count + data.NewPronunciations.Count > maxPronunciations)
        {
            throw Reject("invalid_response");
        }

        var existing = context.Pronunciations.ToDictionary(item => item.Reference, StringComparer.Ordinal);
        guard.ValidateAccounting(existing.Keys.ToHashSet(StringComparer.Ordinal), data.AcceptedPronunciationRefs,
            result.CorrectionProposals, request.LearningLanguage, "pronunciation_mismatch", false);

        var lexemeIpas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in data.AcceptedPronunciationRefs)
        {
            var pronunciation = existing[reference];
            if (pronunciation.Ipa is null)
            {
                continue;
            }

            if (!TryIpaIdentity(pronunciation.Ipa, out var ipa))
            {
                throw Reject("invalid_accepted_pronunciation");
            }

            if (pronunciation.FormRef is null)
            {
                lexemeIpas.Add(ipa);
            }
        }

        var forms = context.Forms.ToDictionary(form => form.Reference, form => form.FormText, StringComparer.Ordinal);
        var identities = context.Pronunciations.Select(item =>
            (item.FormRef, Text: Identity(item.Text), Ipa: item.Ipa is null ? null : IpaBody(item.Ipa))).ToHashSet();
        foreach (var pronunciation in data.NewPronunciations)
        {
            if (pronunciation is null || !TryIpaIdentity(pronunciation.Ipa, out var ipa)
                || !guard.IsOptionalText(pronunciation.Accent) || !guard.IsOptionalText(pronunciation.Region)
                || !guard.IsOptionalText(pronunciation.MaterialDifferenceNote))
            {
                throw Reject("invalid_pronunciation");
            }

            ValidateOwner(pronunciation.FormRef, pronunciation.Text, pronunciation.Language,
                request.LearningLanguage, context.Lexeme.Lemma, forms);
            if (!identities.Add((pronunciation.FormRef, Identity(pronunciation.Text), ipa)))
            {
                throw Reject("duplicate_pronunciation");
            }

            if (pronunciation.FormRef is null)
            {
                if (pronunciation.MaterialDifferenceNote is not null)
                {
                    throw Reject("invalid_form_justification");
                }

                lexemeIpas.Add(ipa);
            }
        }

        var flaggedLexeme = reviewOnly && result.CorrectionProposals.Any(proposal =>
            existing[proposal.TargetRef].FormRef is null);
        if (lexemeIpas.Count == 0 && !flaggedLexeme)
        {
            throw Reject("missing_lexeme_ipa");
        }

        foreach (var pronunciation in data.NewPronunciations.Where(item => item.FormRef is not null))
        {
            if (pronunciation.MaterialDifferenceNote is null || lexemeIpas.Contains(IpaBody(pronunciation.Ipa)))
            {
                throw Reject("invalid_form_justification");
            }
        }
    }

    private void ValidateOwner(
        string? formRef,
        string text,
        string language,
        string learningLanguage,
        string lemma,
        IReadOnlyDictionary<string, string> forms)
    {
        if (!guard.IsText(text) || language != learningLanguage)
        {
            throw Reject("invalid_pronunciation_owner");
        }

        var expected = lemma;
        if (formRef is not null)
        {
            if (!forms.TryGetValue(formRef, out var formText))
            {
                throw Reject("invalid_pronunciation_owner");
            }

            expected = formText;
        }

        if (Identity(text) != Identity(expected))
        {
            throw Reject("invalid_pronunciation_owner");
        }
    }

    private bool TryIpaIdentity(string? value, out string identity)
    {
        identity = string.Empty;
        if (!guard.IsText(value))
        {
            return false;
        }

        var body = IpaBody(value!);
        if (!guard.IsText(body))
        {
            return false;
        }

        var expectsLetter = true;
        var canStress = true;
        var canModify = false;
        var hasLength = false;
        var marks = new HashSet<char>();
        foreach (var symbol in body.Normalize(NormalizationForm.FormD))
        {
            if (symbol is 'ˈ' or 'ˌ')
            {
                if (!canStress)
                {
                    return false;
                }

                expectsLetter = true;
                canStress = false;
                canModify = false;
            }
            else if (ipaLetters.Contains(symbol))
            {
                expectsLetter = false;
                canStress = true;
                canModify = true;
                hasLength = false;
                marks.Clear();
            }
            else if (symbol is ' ' or '.')
            {
                if (expectsLetter || !canModify)
                {
                    return false;
                }

                expectsLetter = true;
                canStress = true;
                canModify = false;
            }
            else if (symbol is 'ː' or 'ˑ')
            {
                if (!canModify || hasLength)
                {
                    return false;
                }

                hasLength = true;
            }
            else if (Diacritics.Contains(symbol))
            {
                if (!canModify || !marks.Add(symbol))
                {
                    return false;
                }
            }
            else if (symbol is '\u0361' or '\u035c')
            {
                if (!canModify || hasLength)
                {
                    return false;
                }

                expectsLetter = true;
                canStress = false;
                canModify = false;
            }
            else
            {
                return false;
            }
        }

        if (expectsLetter)
        {
            return false;
        }

        identity = body;
        return true;
    }

    private static string IpaBody(string value)
    {
        var body = value.Length >= 2
            && ((value[0] == '[' && value[^1] == ']') || (value[0] == '/' && value[^1] == '/'))
                ? value[1..^1]
                : value;
        return Identity(body);
    }
}
