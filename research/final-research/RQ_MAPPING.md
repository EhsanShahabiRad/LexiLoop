# Research questions

## RQ1

How can a database-first, AI-assisted multilingual dictionary architecture support structured lexical information retrieval, enrichment, and personal vocabulary management within an integrated English–German learning platform?

Status: Completed with limitations. Evidence: Implementation and comparative protocols;structured dictionary/service boundary tests. Challenge: Research benchmarks do not measure actual personal-learning outcomes. Claims not established: No human learning efficacy claim.

## RQ1a

How does the hybrid approach compare with database-only retrieval and direct LLM generation in terms of lexical accuracy, dictionary coverage, response latency, and generation cost?

Status: Completed with limitations. Evidence: research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/analysis.json;research/experiments/german-verbs-translation-only-v1/with-verifier/analysis.json. Challenge: Test04strict94.28to99.58%,correctretention71.62%,commoncoverage75.94to59.91%,additionalUSD0.386164. Claims not established: No universal architecture ranking or error-detection claim.

## RQ1b

How reliably does the hybrid pipeline preserve canonical data, maintain consistent results, and avoid redundant AI requests under repeated and concurrent queries?

Status: Completed with limitations. Evidence: Per-state,repeated/concurrent scopes;canonical postflight and fake-provider tests. Challenge: Missing14Test03outcomes,temporalbatches,33/221repeatedverifierbindingdisagreements. Claims not established: No complete population-level reliability or real-user-load guarantee.
