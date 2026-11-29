using MeydanCleanApi.Template.Application.Abstractions.Auth;
using MeydanCleanApi.Template.Application.Abstractions.Messaging;
using MeydanCleanApi.Template.Application.Abstractions.Repositories;
using MeydanCleanApi.Template.Application.Abstractions.Storage;
using MeydanCleanApi.Template.Application.Constants.FileStorage;
using MeydanCleanApi.Template.Domain.Constants;
using MeydanCleanApi.Template.Domain.Entities.Files;
using MeydanCleanApi.Template.Domain.Enums;

namespace MeydanCleanApi.Template.Application.Features.Files.Queries.GetFileDownloadUrl;

/// <summary>
/// Query handler producing a time limited link that serves a stored file.
/// </summary>
/// <remarks>
/// <para>
/// Uploading a file and attaching it to a record is only half the job: a client still needs an
/// address to show or download it from. The storage providers can already sign such a link, so this
/// handler is the step that decides whether the caller may have one.
/// </para>
/// <para>
/// Initializes a new instance of the <see cref="GetFileDownloadUrlQueryHandler"/> class.
/// </para>
/// </remarks>
public sealed class GetFileDownloadUrlQueryHandler(
    IReadRepository<FileEntity, Guid> fileReadRepository,
    IFileStorageCoordinator coordinator,
    ICurrentUserService currentUser) : IRequestHandler<GetFileDownloadUrlQuery, BaseResponse<GetFileDownloadUrlQueryResponse>>
{
    private readonly IReadRepository<FileEntity, Guid> _fileReadRepository = fileReadRepository;
    private readonly IFileStorageCoordinator _coordinator = coordinator;
    private readonly ICurrentUserService _currentUser = currentUser;

    /// <inheritdoc />
    public async Task<BaseResponse<GetFileDownloadUrlQueryResponse>> Handle(GetFileDownloadUrlQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 1. Load the record. Nothing is modified here, so tracking stays off.
        var fileEntity = await _fileReadRepository.GetByIdOrThrowAsync(request.Id, ct: ct);

        // 2. A pending row has a path but no bytes behind it. Handing out a link would produce a
        //    confusing 404 later, so refuse here with the reason instead.
        if (fileEntity.FileStatusId != (int)FileStatusType.Uploaded)
        {
            throw ConflictException.WithCode(ErrorCodes.FileNotUploaded);
        }

        // 3. Decide whether this caller may have a link.
        //
        //    Files in a "public/" container are the ones meant to be shown to anybody: product
        //    images, category pictures, avatars. Any signed-in caller may link to those.
        //
        //    Everything else is private, and this template cannot tell who owns it: a file belongs
        //    to nobody until some record points at it, which is why FileEntity has no owner column.
        //    Admin is therefore the only answer available here.
        //
        //    A real project replaces this branch with its own check: load the record the file hangs
        //    off and ask whether the caller may read that record. The attachment table is where that
        //    answer lives.
        //    Both admin roles count, which is what the Admin authorization policy means by
        //    RequireRole(SuperAdmin, Admin). Checking only the literal "Admin" would lock out the
        //    very account the seeder creates, whose role is SuperAdmin.
        if (!FileStorageContainers.IsPublic(fileEntity.Path) && !IsAdministrator())
        {
            throw ForbiddenException.WithCode();
        }

        // 4. Let the provider sign it. Local disk signs with an HMAC of its own; a cloud provider
        //    returns its own presigned URL, and the bytes never pass through this API.
        var url = await _coordinator.CreatePresignedDownloadUrlAsync(fileEntity, ct);

        return BaseResponse<GetFileDownloadUrlQueryResponse>.Success(
            new GetFileDownloadUrlQueryResponse(fileEntity.Id, url));
    }

    /// <summary>
    /// Returns whether the caller holds either administrative role.
    /// </summary>
    /// <remarks>
    /// Mirrors the Admin authorization policy, which accepts SuperAdmin as well. The two must agree:
    /// an endpoint that lets SuperAdmin through while this refuses it would be confusing to debug.
    /// </remarks>
    private bool IsAdministrator()
        => _currentUser.Roles.Contains(RoleConstants.SuperAdmin)
        || _currentUser.Roles.Contains(RoleConstants.Admin);
}
