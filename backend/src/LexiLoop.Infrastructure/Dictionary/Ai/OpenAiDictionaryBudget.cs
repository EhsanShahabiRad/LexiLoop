using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

internal sealed class OpenAiDictionaryBudget(bool enforceCostLimits = true)
{
    private readonly Dictionary<string, Totals> chains = new(StringComparer.Ordinal);
    private readonly Totals shared = new();
    private decimal jobUsd;

    internal Reservation Reserve(string? chainKey, int input, int output)
    {
        if (input is <= 0 or > OpenAiDictionaryPolicy.MaxInputTokens)
        {
            throw OpenAiDictionaryPolicy.Reject("input_token_limit");
        }

        var cost = input * OpenAiDictionaryPolicy.InputUsdPerToken
            + output * OpenAiDictionaryPolicy.OutputUsdPerToken;
        if (enforceCostLimits && jobUsd + cost > OpenAiDictionaryPolicy.MaxJobUsd)
        {
            throw OpenAiDictionaryPolicy.Reject("job_cost_limit");
        }

        var totals = shared;
        if (chainKey is not null && !chains.TryGetValue(chainKey, out totals))
        {
            totals = new();
            chains.Add(chainKey, totals);
        }

        if (chainKey is null)
        {
            Check(shared.Input + input, shared.Output + output, shared.Usd + cost);
            foreach (var chain in chains.Values)
            {
                Check(chain.Input + shared.Input + input, chain.Output + shared.Output + output,
                    chain.Usd + shared.Usd + cost);
            }
        }
        else
        {
            Check(totals.Input + shared.Input + input, totals.Output + shared.Output + output,
                totals.Usd + shared.Usd + cost);
        }

        totals.Input += input;
        totals.Output += output;
        totals.Usd += cost;
        jobUsd += cost;
        return new(totals, input, output, cost);
    }

    internal void Settle(Reservation reservation, int input, int output, int reasoning)
    {
        if (input <= 0 || input > reservation.Input || output < 0 || output > reservation.Output
            || reasoning < 0 || reasoning > output)
        {
            throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
        }

        var actual = input * OpenAiDictionaryPolicy.InputUsdPerToken
            + output * OpenAiDictionaryPolicy.OutputUsdPerToken;
        reservation.Totals.Input -= reservation.Input - input;
        reservation.Totals.Output -= reservation.Output - output;
        reservation.Totals.Usd -= reservation.Usd - actual;
        jobUsd -= reservation.Usd - actual;
        reservation.Input = input;
        reservation.Output = output;
        reservation.Reasoning = reasoning;
        reservation.Usd = actual;
        reservation.IsSettled = true;
    }

    private void Check(int input, int output, decimal usd)
    {
        if (input > OpenAiDictionaryPolicy.MaxChainInputTokens
            || output > OpenAiDictionaryPolicy.MaxChainOutputTokens
            || enforceCostLimits && usd > OpenAiDictionaryPolicy.MaxChainUsd)
        {
            throw OpenAiDictionaryPolicy.Reject("chain_budget_limit");
        }
    }

    internal sealed class Totals
    {
        internal int Input;
        internal int Output;
        internal decimal Usd;
    }

    internal sealed class Reservation(Totals totals, int input, int output, decimal usd)
    {
        internal Totals Totals { get; } = totals;
        internal int Input { get; set; } = input;
        internal int Output { get; set; } = output;
        internal int Reasoning { get; set; }
        internal decimal Usd { get; set; } = usd;
        internal bool IsSettled { get; set; }
    }
}
