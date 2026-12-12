---
name: ef-migration
description: Change the PostgreSQL schema via EF Core entities and migrations. Use when adding tables, columns, indexes, pgvector or full-text search columns.
---

# Schema change

1. Change the entity in Domain and its `IEntityTypeConfiguration<T>` in Infrastructure. Every table has `WorkspaceId`; add `RepositoryId` where applicable, and index on them.
2. Relationship edges: columns for source id, target id, type, origin (`Deterministic|SourceLink|AiInferred`), confidence, evidence, knowledge version.
3. Generate: `dotnet ef migrations add <Name> -p src/CodebaseIntelligence.Infrastructure -o Persistence/Migrations   (uses the design-time factory; run `dotnet tool restore` first)`
4. Read the generated SQL/migration. Check indexes (GIN for tsvector, HNSW/IVFFlat for vectors), nullability, and cascade rules. Never edit a migration that has been applied elsewhere; add a new one.
5. Use deterministic keys so upserts (`ON CONFLICT`) keep ingestion idempotent.
6. Apply to a Testcontainers Postgres in an integration test and verify the model matches (no pending model changes).
7. Do not drop or rename columns holding knowledge without a data-preserving step and an ADR.

