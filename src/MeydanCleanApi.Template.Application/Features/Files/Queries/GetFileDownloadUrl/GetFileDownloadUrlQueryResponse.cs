namespace MeydanCleanApi.Template.Application.Features.Files.Queries.GetFileDownloadUrl;

/// <summary>
/// Response payload carrying a link that serves a stored file.
/// </summary>
/// <param name="FileId">Identifier of the file the link points at.</param>
/// <param name="Url">
/// The link. It expires, so it is fetched when it is about to be used rather than stored.
/// </param>
public sealed record GetFileDownloadUrlQueryResponse(Guid FileId, string Url);
