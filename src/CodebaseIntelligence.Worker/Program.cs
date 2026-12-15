using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Infrastructure;
using CodebaseIntelligence.Ingestion;
using CodebaseIntelligence.Knowledge;
using CodebaseIntelligence.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddKnowledge(builder.Configuration);
builder.Services.AddDotNetAnalysis();
builder.Services.AddTypeScriptAnalysis(builder.Configuration);
builder.Services.AddIngestion(builder.Configuration);
builder.Services.AddHostedService<IngestionWorker>();
builder.Services.AddHostedService<KnowledgeIndexWorker>();

var host = builder.Build();
host.Run();
