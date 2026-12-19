## What and why

<!-- One or two sentences. Link the issue, for example "Closes #123". -->

## Checklist

- [ ] `dotnet build CodebaseIntelligence.slnx` and `dotnet test --solution CodebaseIntelligence.slnx` pass
- [ ] `dotnet format CodebaseIntelligence.slnx --verify-no-changes` is clean
- [ ] A test covers the change (a new MCP tool has a test proving it delegates to Application and respects workspace authorization)
- [ ] Dependency direction holds (Domain depends on nothing; MCP, controllers and connectors hold no ingestion, SQL or ranking logic)
- [ ] Every new record is workspace-scoped and carries provenance; facts and AI-generated output stay separate
- [ ] No new infrastructure dependency, and no applied EF migration edited, unless agreed in an issue
- [ ] `docs/plan.md` checkboxes and `docs/decisions/` updated where touched
- [ ] No real names, keys, URLs, credentials or source code from private repositories in the diff
- [ ] If AI helped write this, I said which tool above and I have read and run the change
