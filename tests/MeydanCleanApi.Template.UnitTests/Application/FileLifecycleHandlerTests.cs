using MeydanCleanApi.Template.Application.Abstractions.Auth;
using MeydanCleanApi.Template.Application.Abstractions.Storage;
using MeydanCleanApi.Template.Application.Common.Models.FileStorage;
using MeydanCleanApi.Template.Application.Features.Files.Commands.ConfirmFileUpload;
using MeydanCleanApi.Template.Application.Features.Files.Commands.DeleteFile;
using MeydanCleanApi.Template.Domain.Constants;
using MeydanCleanApi.Template.Domain.Entities.Files;
using MeydanCleanApi.Template.Domain.Enums;
using MeydanCleanApi.Template.Domain.Exceptions;
using MeydanCleanApi.Template.UnitTests.Common;

namespace MeydanCleanApi.Template.UnitTests.Application;

/// <summary>
/// Covers confirming an upload and deleting a file.
/// </summary>
/// <remarks>
/// These two handlers hold the irreversible half of the file flow. Confirming marks a row as having
/// real bytes behind it, which everything downstream then trusts; deleting removes those bytes for
/// good. So what is pinned down here is the order of the steps and what happens when one of them
/// fails, rather than the happy path alone.
/// </remarks>
public sealed class FileLifecycleHandlerTests
{
    [Fact]
    public async Task AnUploadStorageConfirms_IsMarkedConfirmedAndSaved()
    {
        var file = PendingFile();
        var unitOfWork = new StubUnitOfWork();
        var handler = new ConfirmFileUploadCommandHandler(
            new StubReadRepository<FileEntity, Guid>(file),
            new StubCoordinator { ConfirmResult = true },
            unitOfWork);

        var result = await handler.Handle(new ConfirmFileUploadCommand(file.Id), TestContext.Current.CancellationToken);

        result.IsSucceed.ShouldBeTrue();
        result.Data!.FileId.ShouldBe(file.Id);
        unitOfWork.SaveCount.ShouldBe(1);
    }

    // The bytes never arriving is the ordinary failure here: a client asked for a link and then gave
    // up. What matters is that nothing is written, so the row stays Pending and the clean-up job can
    // still deal with it. A save on this path would leave a row claiming bytes that do not exist.
    [Fact]
    public async Task AnUploadStorageCannotFind_IsRefusedAndNothingIsSaved()
    {
        var file = PendingFile();
        var unitOfWork = new StubUnitOfWork();
        var handler = new ConfirmFileUploadCommandHandler(
            new StubReadRepository<FileEntity, Guid>(file),
            new StubCoordinator { ConfirmResult = false },
            unitOfWork);

        var exception = await Should.ThrowAsync<ConflictException>(
            () => handler.Handle(new ConfirmFileUploadCommand(file.Id), TestContext.Current.CancellationToken));

        exception.Error.Code.ShouldBe(ErrorCodes.FileNotUploaded);
        unitOfWork.SaveCount.ShouldBe(0);
    }

    [Fact]
    public async Task ConfirmingAFileThatDoesNotExist_ComesBackAsNotFound()
    {
        var handler = new ConfirmFileUploadCommandHandler(
            new StubReadRepository<FileEntity, Guid>(),
            new StubCoordinator(),
            new StubUnitOfWork());

        await Should.ThrowAsync<IdNotFoundException>(
            () => handler.Handle(new ConfirmFileUploadCommand(Guid.NewGuid()), TestContext.Current.CancellationToken));
    }

    // The order is the whole point. Removing the stored object cannot be undone, so it must come
    // after the row has gone and the save has succeeded: if something still references the row, the
    // save fails and the bytes are still there to try again with. The other order would destroy the
    // file and then leave a row pointing at nothing.
    [Fact]
    public async Task DeletingAFile_RemovesTheRowBeforeTheStoredBytes()
    {
        var file = UploadedFile();
        var writes = new StubWriteRepository<FileEntity, Guid>();
        var coordinator = new StubCoordinator();
        var unitOfWork = new RecordingUnitOfWork(coordinator);

        var handler = new DeleteFileCommandHandler(
            new StubReadRepository<FileEntity, Guid>(file),
            writes,
            coordinator,
            new StubUser(RoleConstants.Admin),
            unitOfWork);

        var result = await handler.Handle(new DeleteFileCommand(file.Id), TestContext.Current.CancellationToken);

        result.IsSucceed.ShouldBeTrue();
        writes.HardDeleted.ShouldBe([file]);
        coordinator.Deleted.ShouldBe([file]);

        // Both steps inside one transaction, and the save landed before storage was touched.
        unitOfWork.TransactionCount.ShouldBe(1);
        unitOfWork.SaveCount.ShouldBe(1);
        coordinator.SaveCountWhenDeleted.ShouldBe(1);
    }

    [Fact]
    public async Task DeletingAFileThatDoesNotExist_TouchesNothing()
    {
        var writes = new StubWriteRepository<FileEntity, Guid>();
        var coordinator = new StubCoordinator();

        var handler = new DeleteFileCommandHandler(
            new StubReadRepository<FileEntity, Guid>(),
            writes,
            coordinator,
            new StubUser(RoleConstants.Admin),
            new StubUnitOfWork());

        await Should.ThrowAsync<IdNotFoundException>(
            () => handler.Handle(new DeleteFileCommand(Guid.NewGuid()), TestContext.Current.CancellationToken));

        writes.HardDeleted.ShouldBeEmpty();
        coordinator.Deleted.ShouldBeEmpty();
    }

    private static FileEntity PendingFile() => NewFile(FileStatusType.Pending);

    private static FileEntity UploadedFile() => NewFile(FileStatusType.Uploaded);

    private static FileEntity NewFile(FileStatusType status) => new()
    {
        Id = Guid.NewGuid(),
        FileStorageId = (int)FileStorageType.Local,
        FileStatusId = (int)status,
        OriginalFileName = "x.png",
        ContentType = "image/png",
        SizeInBytes = 12,
        Path = "public/products/x.png"
    };

    // Wired to the coordinator so the test can see what the save count was at the moment storage was
    // asked to delete. That is what makes the ordering assertion real rather than a guess from two
    // separate counters.
    private sealed class RecordingUnitOfWork(StubCoordinator coordinator) : StubUnitOfWork
    {
        public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
        {
            var saved = await base.SaveChangesAsync(ct);
            coordinator.SaveCount = SaveCount;
            return saved;
        }
    }

    private sealed class StubCoordinator : IFileStorageCoordinator
    {
        public bool ConfirmResult { get; init; }

        public List<FileEntity> Deleted { get; } = [];

        public int SaveCount { get; set; }

        public int SaveCountWhenDeleted { get; private set; }

        public Task<bool> ConfirmUploadedAsync(FileEntity fileEntity, CancellationToken ct = default)
        {
            if (ConfirmResult)
            {
                fileEntity.FileStatusId = (int)FileStatusType.Uploaded;
            }

            return Task.FromResult(ConfirmResult);
        }

        public Task DeleteFromStorageAsync(FileEntity fileEntity, CancellationToken ct = default)
        {
            Deleted.Add(fileEntity);
            SaveCountWhenDeleted = SaveCount;
            return Task.CompletedTask;
        }

        public Task<FileEntity> CreatePendingAsync(FileUploadModel file, string container, string? subFolder = null, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<string> CreatePresignedUploadUrlAsync(FileEntity fileEntity, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<string> CreatePresignedDownloadUrlAsync(FileEntity fileEntity, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    private sealed class StubUser(params string[] roles) : ICurrentUserService
    {
        public Guid? UserId => Guid.Empty;
        public string? Email => "caller@example.com";
        public IReadOnlyList<string> Roles { get; } = roles;
        public bool IsAuthenticated => true;
    }
}
