using MeydanCleanApi.Template.Application.Abstractions.Messaging;

namespace MeydanCleanApi.Template.Application.Features.Files.Queries.GetFileDownloadUrl;

/// <summary>
/// CQRS Query asking for a time limited link that serves a stored file.
/// </summary>
/// <param name="Id">Identifier of the file to produce a link for.</param>
public sealed record GetFileDownloadUrlQuery(Guid Id) : IRequest<BaseResponse<GetFileDownloadUrlQueryResponse>>;
