using MeydanCleanApi.Template.Application.Abstractions.Options;
using MeydanCleanApi.Template.Domain.Exceptions;
using Microsoft.Extensions.Configuration;

namespace MeydanCleanApi.Template.Persistence.Options;

/// <summary>
/// The database connection, read from the standard <c>ConnectionStrings</c> section
/// (environment variable: <c>ConnectionStrings__DefaultConnection</c>).
/// </summary>
/// <remarks>
/// Not bound through <c>IOptions</c>: EF Core needs the value while the services are being registered, before
/// any option can be resolved. The record still names the section and the key, so no caller spells them out.
/// </remarks>
public sealed record DatabaseOptions : IOptionSection
{
    /// <inheritdoc />
    public static string SectionName => "ConnectionStrings";

    /// <summary>The PostgreSQL connection string. Holds the database password, so it is a secret.</summary>
    public string DefaultConnection { get; init; } = string.Empty;

    /// <summary>The key as written in configuration files and error messages: <c>ConnectionStrings:DefaultConnection</c>.</summary>
    public static string ConfigurationKey => $"{SectionName}:{nameof(DefaultConnection)}";

    /// <summary>Reads the connection string, failing with the key's name when it is missing.</summary>
    /// <exception cref="ConfigurationMissingException">The connection string is missing or empty.</exception>
    public static string ReadConnectionString(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(nameof(DefaultConnection));

        return string.IsNullOrWhiteSpace(connectionString)
            ? throw ConfigurationMissingException.ForSection(SectionName, nameof(DefaultConnection))
            : connectionString;
    }
}
