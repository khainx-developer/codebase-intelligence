using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Connectors.Documents;
using CodebaseIntelligence.Connectors.Jira;
using CodebaseIntelligence.Infrastructure;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.Ingestion;
using CodebaseIntelligence.Knowledge;
using CodebaseIntelligence.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddKnowledge(builder.Configuration);
builder.Services.AddDotNetAnalysis();
builder.Services.AddTypeScriptAnalysis(builder.Configuration);
builder.Services.AddIngestion(builder.Configuration);
builder.Services.AddJiraConnector(builder.Configuration);
builder.Services.AddDocumentConnector(builder.Configuration);
builder.Services.AddHostedService<IngestionWorker>();
builder.Services.AddHostedService<KnowledgeIndexWorker>();
builder.Services.AddHostedService<JiraSyncWorker>();

var host = builder.Build();
await host.Services.MigrateOnStartupAsync(builder.Configuration, host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
host.Run();
