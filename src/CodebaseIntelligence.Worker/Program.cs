using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Infrastructure;
using CodebaseIntelligence.Ingestion;
using CodebaseIntelligence.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddDotNetAnalysis();
builder.Services.AddTypeScriptAnalysis(builder.Configuration);
builder.Services.AddIngestion(builder.Configuration);
builder.Services.AddHostedService<IngestionWorker>();

var host = builder.Build();
host.Run();
