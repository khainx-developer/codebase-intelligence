using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    [Required]
    public string ConnectionString { get; set; } = string.Empty;
}
