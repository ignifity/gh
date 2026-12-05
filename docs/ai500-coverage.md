# AI-500 coverage (31 October 2026)

Every sub skill from the official study guide (updated 16 July 2026), mapped to a Gatehouse item or a lab. Product means it is built in Gatehouse; Lab means a small Python or Foundry exercise in `labs/`; Read means documentation only. Update this table in the same pull request as any plan change.

## 1. Architect multi-agent solutions (15 to 20 percent)

| Sub skill | Covered by | Stage |
|---|---|---|
| Decompose goals into workflows, agents and tools | The phase model and the hub and spoke split in the architecture | Done |
| Design workflows with agents, subagents, control loops, human in the loop | Hub and spokes, the state machine, gates at every phase | Slice 1 |
| Specify agent personas, scopes, boundaries, autonomy levels | One prompt file per spoke with scope and refusal rules; spokes never write | Slice 1 |
| Specify tool scopes, permission boundaries, authentication | Three box identity model; read only MCP tools | Foundation, slice 2 |
| Specify protocols between agents and components | CloudEvents on Event Grid, Service Bus sessions, MCP, A2A in slice 3 | Slice 1 to 3 |
| Design controls for human AI experience and responsible AI | Readiness gate that stops and asks; assumptions and open questions first; citations | Slice 1 |
| Design short term and long term memory with context sharing | Memory tiers named: session, shared team, long term semantic, lifecycle, tenant isolation | Foundation |
| Match task demands to model family capacities | Small model for mechanical steps, large for requirements, recorded in App Configuration per agent | Slice 1 |
| Integration components for agent to agent, tool and knowledge routing | Event Grid plus Service Bus; MCP server; pgvector | Slice 1, 2 |
| Zero Trust components: per agent identity, lateral movement, compliance mapping | One identity per component with resource scoped roles; the governance gaps table | Foundation |
| Multi tier state persistence with lifecycle and tenant isolation | Cosmos containers per tier, retention policy, one tenant per deployment | Slice 2 |
| Compute components meeting scale, reliability, cost | Container Apps with KEDA on queue length, Functions for intake, cost per run | Foundation, slice 2 |
| Observability: cross service trace correlation, reasoning path logs, replay | Correlation id from service hook to agent call; evidence store plus trace for replay | Slice 1, 2 |
| Monitoring: coordination tracking, drift and regression, remediation | Workbook; golden set scores tracked per prompt version; dead letter queries and reminder events | Slice 2 |
| Developer tools: dev containers, VS Code extensions, CLI, dependency management, AI instructions | Dev container in the repo, Foundry VS Code extension, az and azd, central package management, a `CLAUDE.md` style instructions file for coding agents | Foundation |

## 2. Develop multi-agent solutions in Azure (30 to 35 percent)

| Sub skill | Covered by | Stage |
|---|---|---|
| Advanced prompt engineering: examples, dynamic context, defensive guidelines, prompt lifecycle | Versioned prompts with examples, context injection from retrieval, injection defences, version gate in CI | Slice 1 |
| Context aware multi agent behaviours | Phase spokes read the approved artifact of the previous phase | Slice 2 |
| Fine tuning strategy, data and frequency | Lab: a written plan on the synthetic corpus, no training run | Lab |
| Context management: accumulation, retrieval, injection, compaction | Context builder in the hub with per source and combined limits; compaction of long inputs | Slice 1 |
| Memory strategies: security, compliance, lifecycle, storage, sessions | Memory tiers, retention policy, Service Bus sessions per work item | Slice 2 |
| Multi agent RAG: chunking, embedding quality, retrieval precision | pgvector knowledge base, golden set for retrieval, hybrid behind a flag | Slice 2 |
| Knowledge integration: search, RAG, MCP sources, semantic search | Standards retrieval plus the MCP server as a knowledge source for other agents | Slice 2 |
| Function calling, specified tool use, dynamic tool use | Agent Framework tools on the spokes (read only), hub tools in code | Slice 1 |
| Build MCP servers and clients: Functions, Logic Apps, API Management | MCP server on Functions, consumed by the hub; Lab: one Logic Apps or API Management MCP host | Slice 2, Lab |
| Tool error handling and fallback | Retrieval fallback to lexical with the same filter; capability errors fall back, authorization errors propagate | Slice 2 |
| Tool result validation and quality checks | Schema validation, citation check, tool response guardrail | Slice 1 |
| Orchestration patterns: hub and spoke, sequential, parallel, peer to peer, orchestrator subagent | Hub and spoke, sequential phases, parallel backlog plus design in slice 2, orchestrator subagent; Read: peer to peer | Slice 1, 2 |
| Human in the loop: approvals, overrides, edge cases | Gates, approve as edited, DecisionRequired state | Slice 1 |
| Caching: prompt, semantic, response | Response cache and semantic cache on Redis; Read: prompt caching on Azure OpenAI | Slice 2 |
| Scaling and control of spawning, batching, concurrency | KEDA scale rules, sessions, token budget per run, max concurrent runs in configuration | Slice 2 |
| Integrate existing agents with A2A and MCP | A2A integration of the coding agent in slice 3; MCP in slice 2 | Slice 2, 3 |
| Frameworks: Agent Framework, LangChain, LangGraph | Agent Framework for .NET in the product; Lab: LangGraph hello world in Python | Slice 1, Lab |
| Hugging Face Transformers | Lab: run a small local model and compare with the Foundry deployment | Lab |
| Middleware: logging, authorization, exception handling | Agent Framework middleware on every spoke for the usage line, identity check and exception to RunFailed | Slice 1 |

## 3. Evaluate, optimize and monitor (20 to 25 percent)

| Sub skill | Covered by | Stage |
|---|---|---|
| Human review process in Foundry | Foundry evaluation results reviewed before a prompt version is pointed at | Slice 1 |
| Evaluations for memory, knowledge, tools and prompts | Golden sets for retrieval, tools and prompts in the Python runner | Slice 1, 2 |
| Optimize task duration: parallelism, rate limits | Parallel step in slice 2; rate limiting on Redis | Slice 2 |
| Diagnose context window issues | Compaction tests on long inputs; a written note on sliding window amnesia and summary drift from the golden set runs | Slice 2 |
| Continuous improvement: LLM as judge, synthetic data, optimization loops, user feedback | LLM as judge and synthetic data in the runner; rejection comments feed the golden set | Slice 1 |
| Monitoring reliability: health, failures, correlation, drift, regression, remediation | Workbook, dead letter queries, reminder events, score tracking per version | Slice 2 |
| Monitoring availability, performance, SLA | Container Apps and Functions metrics in the workbook | Slice 2 |
| Token usage: limits, loop controls, tool calls | Token budget per run, loop guard in the hub, tool call count in the trace | Slice 2 |
| Cost monitoring: usage, quotas, allocations, chargebacks | Cost line per run, budget alert, quota per deployment | Slice 2 |
| Tracing in Foundry: tokens, prompts, correlation ids, alerting, execution tracking | Foundry tracing wired from the spokes with the correlation id; alert on RunFailed | Slice 1 |

## 4. Secure, govern and deploy (20 to 25 percent)

| Sub skill | Covered by | Stage |
|---|---|---|
| Resource access: identity based, network boundaries, policies, RBAC | Three box model, resource scoped roles; Lab: private endpoint on Cosmos | Foundation, Lab |
| Authentication flows: impersonation, on behalf of, API keys, OAuth 2.0 | Federated credential to the sign in app now; on behalf of designed for Teams; the one inbound header value as the API key example | Foundation |
| Secrets: Key Vault, certificates, rotation, RBAC, encryption | Key Vault with RBAC, rotation of the header value, no access policies | Foundation |
| Shift left security, AI Red Teaming Agent | One Red Teaming Agent run against the requirements spoke before the demo | Slice 3 |
| Multi intervention guardrails: inputs, tool calls, tool responses, outputs | Four points in the hub, results in the context hash | Slice 1 |
| Custom guardrails for domain constraints | Citation check and "no invented business rules" check from the readiness lesson | Slice 1 |
| Guardrail testing with synthetic data | Synthetic injection and PII cases in the golden set | Slice 1 |
| Release methodology: DTAP, blue green, canary | Pin file plus Container Apps revision traffic split written up as both | Foundation |
| Multi environment release, rollback, release management | dev and demo resource groups, rollback is the previous pin | Foundation, slice 3 |
| Testing: unit, regression, integration, automated evaluations | xUnit with real fixtures, evaluation stage, integration run on the synthetic corpus | Slice 1 |
| CI/CD with infrastructure as code and testing | Bicep deployed by the pipeline with workload identity federation | Foundation |

## Labs list

| Lab | Covers | Hours |
|---|---|---|
| LangGraph hello world | Frameworks | 2 |
| Hugging Face local model | Transformers | 2 |
| Fine tuning plan | Fine tuning strategy | 1 |
| Logic Apps or API Management MCP host | MCP hosts | 3 |
| Private endpoint on Cosmos | Network boundaries | 2 |
