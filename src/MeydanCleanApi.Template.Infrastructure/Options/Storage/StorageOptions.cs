namespace MeydanCleanApi.Template.Infrastructure.Options.Storage;

/// <summary>
/// Settings that apply to file storage as a whole rather than to one provider. Bound from the
/// <c>Storage</c> section, which also holds each provider's own subsection.
/// </summary>
public sealed record StorageOptions : IOptionSection
{
    /// <inheritdoc />
    public static string SectionName => "Storage";

    /// <summary>
    /// Gets or init-sets the provider new uploads are written to. Defaults to <see cref="FileStorageType.Local"/>.
    /// </summary>
    /// <remarks>
    /// Only new uploads follow this. Every file records the provider it was stored on, so switching
    /// here leaves existing files readable where they are rather than stranding them.
    /// </remarks>
    public FileStorageType DefaultProvider { get; init; } = FileStorageType.Local;

    /// <summary>Message shown at startup when <see cref="DefaultProvider"/> names a provider with no implementation.</summary>
    public const string ValidationMessage =
        "Storage:DefaultProvider names a storage provider that is not registered. Use one that has an " +
        "IFileStorageService implementation, such as Local or Supabase.";
}
