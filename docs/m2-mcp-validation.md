# M2 manual validation: external agent over MCP

Purpose: close the open M2 item in [plan.md](plan.md) ("Manual validation with one real AI coding agent against the two repos; record findings"). This is run by a person with a real agent. Automated tests do not count.

Written for: the developer running the platform locally who has an AI coding agent that supports Streamable HTTP MCP servers.

## Setup

1. Start the stack: `scripts/release.sh up`. Confirm `scripts/release.sh status` shows the API, Worker and web running.
2. Confirm both repos are indexed at a current commit. A repo ingested before ADR 0032 has no file content until the same commit is ingested again; re-ingest it first, or knowledge and vector answers will be thin.
3. Use a workspace API key (not the admin secret) that can read both repos. Keep it in the agent's own config only. Do not paste it into this document, into chat logs, or into the repo.
4. Register the MCP server in the agent with URL `http://localhost:5088/mcp` and the header `Authorization: Bearer <workspace key>`.
5. Confirm the agent lists these tools: `list_repositories`, `search_code`, `get_symbol`, `get_dependencies`, `get_architecture`, `get_knowledge_context`, `search_requirements`, `get_issue_context`, `get_related_issues`, `search_documentation`, `get_document_section`.

## Questions

Ask each question in a fresh conversation so the agent cannot use earlier answers. For each one, record what the agent called, what it got back, and whether the answer matched the source.

| # | Question (ask the agent in plain words) | Expected tool path | Pass when |
|---|---|---|---|
| Q1 | Which repositories are indexed in this workspace? | `list_repositories` | Both repos appear with their last indexed commit. |
| Q2 | Where is the class `<known C# type>` defined, and what file and lines? | `search_code` then `get_symbol` | The file path and line range match the source at that commit. |
| Q3 | What does `<known C# method>` call, and what calls it? | `get_symbol`, `get_dependencies` | Listed callers and callees exist in the source. No invented edges. |
| Q4 | What does the TypeScript module `<known module>` import? | `get_dependencies` | Imports match the file. Unresolved imports are reported as gaps, not guessed. |
| Q5 | How are the projects in the C# repo structured? | `get_architecture` | Projects and dependencies match the `.csproj` files; gaps are listed. |
| Q6 | Explain how `<known feature>` works, with evidence. | `get_knowledge_context` | Facts, inferred items and gaps are kept separate. Each fact cites a path and line range. |
| Q7 | Which tests cover `<known type>`? | `search_code` or `get_dependencies` | Test methods named in the answer exist in the test project. |
| Q8 | Find the code related to "<natural-language concept with no exact identifier>". | `get_knowledge_context` | At least one relevant symbol is returned. A miss is recorded as a miss. |
| Q9 | Ask for a symbol that does not exist. | `get_symbol` | The agent reports not found. It does not invent one. |
| Q10 | Ask for a file from the other workspace's repo using this key. | any | Access is refused or the repo is absent. Nothing from another workspace is returned. |
| Q11 | Ask for more results than the limit (for example a very broad search). | `search_code` | The response carries a truncation flag or warning, and the agent reports it. |

Substitute `<known ...>` with names you have checked in the source first.

## What to check on every answer

- **Evidence:** every fact has a repository, commit, path and line range that exists at that commit.
- **No invention:** no symbol, edge or file appears that is absent from the source.
- **Bounded output:** no full-source dump by default.
- **Gaps:** unresolved items are reported as gaps.
- **Audit:** each tool call appears in the MCP audit log for the workspace.

## Findings

Record one row per question after the run.

| # | Result (pass / partial / fail) | Tool calls made | Notes (what was wrong, with evidence) |
|---|---|---|---|
| Q1 | | | |
| Q2 | | | |
| Q3 | | | |
| Q4 | | | |
| Q5 | | | |
| Q6 | | | |
| Q7 | | | |
| Q8 | | | |
| Q9 | | | |
| Q10 | | | |
| Q11 | | | |

Agent used (name and version): ______________________
Commits of the two repos at run time: ______________________
Run date: ______________________
Overall verdict and follow-up issues: ______________________

When every row is recorded and the verdict is written here, the M2 box in [plan.md](plan.md) can be ticked by the person who ran it. Do not tick it from a test run.
