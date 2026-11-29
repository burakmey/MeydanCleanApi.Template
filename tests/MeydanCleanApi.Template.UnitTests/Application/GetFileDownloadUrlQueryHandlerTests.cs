using System.Linq.Expressions;
using MeydanCleanApi.Template.Application.Abstractions.Auth;
using MeydanCleanApi.Template.Application.Abstractions.Repositories;
using MeydanCleanApi.Template.Application.Abstractions.Storage;
using MeydanCleanApi.Template.Application.Common.Models.FileStorage;
using MeydanCleanApi.Template.Application.Common.Models.Pagination;
using MeydanCleanApi.Template.Application.Constants.FileStorage;
using MeydanCleanApi.Template.Application.Features.Files.Queries.GetFileDownloadUrl;
using MeydanCleanApi.Template.Domain.Constants;
using MeydanCleanApi.Template.Domain.Entities.Files;
using MeydanCleanApi.Template.Domain.Enums;
using MeydanCleanApi.Template.Domain.Exceptions;

namespace MeydanCleanApi.Template.UnitTests.Application;

/// <summary>
/// Covers who may obtain a download link. The link is the only thing standing between a caller and
/// the bytes, so the rule that decides whether to hand one out is worth pinning down.
/// </summary>
public sealed class GetFileDownloadUrlQueryHandlerTests
{
    private const string SignedUrl = "/api/v1/files/content/public/products/x.png?expires=1&signature=s";

    private static FileEntity File(string path, FileStatusType status = FileStatusType.Uploaded) => new()
    {
        Id = Guid.NewGuid(),
        FileStorageId = (int)FileStorageType.Local,
        FileStatusId = (int)status,
        OriginalFileName = "x.png",
        ContentType = "image/png",
        SizeInBytes = 12,
        Path = path
    };

    private static GetFileDownloadUrlQueryHandler Handler(FileEntity file, params string[] roles)
        => new(new StubRepository(file), new StubCoordinator(), new StubUser(roles));

    [Fact]
    public async Task APublicFile_IsAvailableToAnySignedInCaller()
    {
        var file = File($"{FileStorageContainers.Public.Products}/x.png");

        var result = await Handler(file, RoleConstants.Customer).Handle(new GetFileDownloadUrlQuery(file.Id), TestContext.Current.CancellationToken);

        result.IsSucceed.ShouldBeTrue();
        result.Data!.Url.ShouldBe(SignedUrl);
        result.Data.FileId.ShouldBe(file.Id);
    }

    [Fact]
    public async Task APrivateFile_IsRefusedToAnOrdinaryCaller()
    {
        var file = File($"{FileStorageContainers.Private.Documents}/x.pdf");

        await Should.ThrowAsync<ForbiddenException>(
            () => Handler(file, RoleConstants.Customer).Handle(new GetFileDownloadUrlQuery(file.Id), TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Both administrative roles count, matching the Admin authorization policy. SuperAdmin is the
    /// role the seeder actually creates, so leaving it out locks out the only account a fresh
    /// install has.
    /// </summary>
    [Theory]
    [InlineData(RoleConstants.Admin)]
    [InlineData(RoleConstants.SuperAdmin)]
    public async Task APrivateFile_IsAvailableToEitherAdministrativeRole(string role)
    {
        var file = File($"{FileStorageContainers.Private.Documents}/x.pdf");

        var result = await Handler(file, role).Handle(new GetFileDownloadUrlQuery(file.Id), TestContext.Current.CancellationToken);

        result.IsSucceed.ShouldBeTrue();
    }

    /// <summary>
    /// A pending row has a path but no bytes behind it, so a link would 404 at the moment it is used.
    /// </summary>
    [Fact]
    public async Task APendingFile_IsRefusedBeforeALinkIsMade()
    {
        var file = File($"{FileStorageContainers.Public.Products}/x.png", FileStatusType.Pending);

        var exception = await Should.ThrowAsync<ConflictException>(
            () => Handler(file, RoleConstants.Admin).Handle(new GetFileDownloadUrlQuery(file.Id), TestContext.Current.CancellationToken));

        exception.Error.Code.ShouldBe(ErrorCodes.FileNotUploaded);
    }

    // -- stubs ---------------------------------------------------------------
    // The project carries no mocking library, so the three dependencies are stubbed by hand. Only
    // the members this handler touches do anything; the rest throw so an unnoticed new call fails
    // the test rather than quietly returning null.

    private sealed class StubUser(string[] roles) : ICurrentUserService
    {
        public Guid? UserId => Guid.Empty;
        public string? Email => "caller@example.com";
        public IReadOnlyList<string> Roles { get; } = roles;
        public bool IsAuthenticated => true;
    }

    private sealed class StubCoordinator : IFileStorageCoordinator
    {
        public Task<string> CreatePresignedDownloadUrlAsync(FileEntity fileEntity, CancellationToken ct = default)
            => Task.FromResult(SignedUrl);

        public Task<FileEntity> CreatePendingAsync(FileUploadModel file, string container, string? subFolder = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<string> CreatePresignedUploadUrlAsync(FileEntity fileEntity, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task DeleteFromStorageAsync(FileEntity fileEntity, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<bool> ConfirmUploadedAsync(FileEntity fileEntity, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    private sealed class StubRepository(FileEntity file) : IReadRepository<FileEntity, Guid>
    {
        public Task<FileEntity> GetByIdOrThrowAsync(Guid id, bool enableTracking = false, IReadOnlyList<Expression<Func<FileEntity, object>>>? includes = null, CancellationToken ct = default)
            => Task.FromResult(file);

        public Task<FileEntity?> GetByIdAsync(Guid id, bool enableTracking = false, IReadOnlyList<Expression<Func<FileEntity, object>>>? includes = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<FileEntity?> FirstOrDefaultAsync(Expression<Func<FileEntity, bool>> predicate, bool enableTracking = false, IReadOnlyList<Expression<Func<FileEntity, object>>>? includes = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<List<FileEntity>> FindAsync(Expression<Func<FileEntity, bool>> predicate, bool enableTracking = false, IReadOnlyList<Expression<Func<FileEntity, object>>>? includes = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<List<FileEntity>> GetAllAsync(IReadOnlyList<Expression<Func<FileEntity, object>>>? includes = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<List<FileEntity>> GetByIdsAsync(IEnumerable<Guid> ids, bool enableTracking = false, IReadOnlyList<Expression<Func<FileEntity, object>>>? includes = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<PagedResponse<FileEntity>> GetPagedAsync(PagedRequest request, Expression<Func<FileEntity, bool>>? predicate = null, IReadOnlyList<Expression<Func<FileEntity, object>>>? includes = null, Func<IQueryable<FileEntity>, IQueryable<FileEntity>>? configureQuery = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<bool> AnyAsync(Expression<Func<FileEntity, bool>> predicate, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<int> CountAsync(Expression<Func<FileEntity, bool>>? predicate = null, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
