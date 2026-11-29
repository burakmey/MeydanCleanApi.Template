using MeydanCleanApi.Template.Application.Abstractions.Storage;
using MeydanCleanApi.Template.Application.Common.Models.FileStorage;
using MeydanCleanApi.Template.Application.Features.Samples.Commands.AttachSampleProductFile;
using MeydanCleanApi.Template.Application.Features.Samples.Commands.DetachSampleProductFile;
using MeydanCleanApi.Template.Domain.Constants;
using MeydanCleanApi.Template.Domain.Entities.Files;
using MeydanCleanApi.Template.Domain.Entities.Samples;
using MeydanCleanApi.Template.Domain.Enums;
using MeydanCleanApi.Template.Domain.Exceptions;
using MeydanCleanApi.Template.UnitTests.Common;

namespace MeydanCleanApi.Template.UnitTests.Application;

/// <summary>
/// Covers attaching a file to a product and detaching it again.
/// </summary>
/// <remarks>
/// This is the pair a new project copies when it gives its own aggregate some files, so the rules
/// they demonstrate matter beyond the sample itself: both sides of the link must exist, the file
/// must have finished uploading, and a caller must not be able to reach a link by naming only half
/// of it.
/// </remarks>
public sealed class SampleProductFileHandlerTests
{
    private static readonly Guid ProductId = Guid.Parse("8c2d4e60-1b53-4f97-9a08-6d3f5b1c7e42");

    [Fact]
    public async Task AnUploadedFile_IsLinkedToTheProduct()
    {
        var file = NewFile(FileStatusType.Uploaded);
        var attachments = new StubWriteRepository<SampleProductFile, Guid>();
        var unitOfWork = new StubUnitOfWork();

        var handler = new AttachSampleProductFileCommandHandler(
            Products(),
            new StubReadRepository<FileEntity, Guid>(file),
            attachments,
            unitOfWork);

        var command = new AttachSampleProductFileCommand(ProductId, file.Id, FilePurposeType.Thumbnail, 3);
        var result = await handler.Handle(command, TestContext.Current.CancellationToken);

        result.IsSucceed.ShouldBeTrue();
        result.Data!.SampleProductId.ShouldBe(ProductId);
        result.Data.FileId.ShouldBe(file.Id);
        unitOfWork.SaveCount.ShouldBe(1);

        var attachment = attachments.Added.ShouldHaveSingleItem();
        attachment.SampleProductId.ShouldBe(ProductId);
        attachment.FilePurposeId.ShouldBe((int)FilePurposeType.Thumbnail);
        attachment.SortOrder.ShouldBe(3);

        // The link shares its key with the file, which is what stops the same file being attached
        // twice: the second attempt collides on the primary key instead of duplicating.
        attachment.Id.ShouldBe(file.Id);
        attachment.FileEntityId.ShouldBe(file.Id);
    }

    // A pending row has a path but nothing behind it yet. Linking one would leave the product
    // pointing at bytes that may never arrive, and every reader downstream would believe them real.
    [Fact]
    public async Task APendingFile_CannotBeLinked()
    {
        var file = NewFile(FileStatusType.Pending);
        var attachments = new StubWriteRepository<SampleProductFile, Guid>();

        var handler = new AttachSampleProductFileCommandHandler(
            Products(),
            new StubReadRepository<FileEntity, Guid>(file),
            attachments,
            new StubUnitOfWork());

        var command = new AttachSampleProductFileCommand(ProductId, file.Id, FilePurposeType.Gallery, 0);

        var exception = await Should.ThrowAsync<ConflictException>(
            () => handler.Handle(command, TestContext.Current.CancellationToken));

        exception.Error.Code.ShouldBe(ErrorCodes.FileNotUploaded);
        attachments.Added.ShouldBeEmpty();
    }

    [Fact]
    public async Task AProductThatDoesNotExist_ComesBackAsNotFound()
    {
        var file = NewFile(FileStatusType.Uploaded);

        var handler = new AttachSampleProductFileCommandHandler(
            new StubReadRepository<SampleProduct, Guid>(),
            new StubReadRepository<FileEntity, Guid>(file),
            new StubWriteRepository<SampleProductFile, Guid>(),
            new StubUnitOfWork());

        var command = new AttachSampleProductFileCommand(ProductId, file.Id, FilePurposeType.Gallery, 0);

        await Should.ThrowAsync<IdNotFoundException>(
            () => handler.Handle(command, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFileThatDoesNotExist_ComesBackAsNotFound()
    {
        var handler = new AttachSampleProductFileCommandHandler(
            Products(),
            new StubReadRepository<FileEntity, Guid>(),
            new StubWriteRepository<SampleProductFile, Guid>(),
            new StubUnitOfWork());

        var command = new AttachSampleProductFileCommand(ProductId, Guid.NewGuid(), FilePurposeType.Gallery, 0);

        await Should.ThrowAsync<IdNotFoundException>(
            () => handler.Handle(command, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DetachingAFile_RemovesTheLinkTheRowAndThenTheBytes()
    {
        var file = NewFile(FileStatusType.Uploaded);
        var link = Link(file.Id);

        var linkWrites = new StubWriteRepository<SampleProductFile, Guid>();
        var fileWrites = new StubWriteRepository<FileEntity, Guid>();
        var coordinator = new StubCoordinator();
        var unitOfWork = new RecordingUnitOfWork(coordinator);

        var handler = new DetachSampleProductFileCommandHandler(
            new StubReadRepository<SampleProductFile, Guid>(link),
            linkWrites,
            new StubReadRepository<FileEntity, Guid>(file),
            fileWrites,
            coordinator,
            unitOfWork);

        var result = await handler.Handle(
            new DetachSampleProductFileCommand(ProductId, file.Id), TestContext.Current.CancellationToken);

        result.IsSucceed.ShouldBeTrue();
        result.Data!.FileId.ShouldBe(file.Id);

        linkWrites.HardDeleted.ShouldBe([link]);
        fileWrites.HardDeleted.ShouldBe([file]);

        // Same reasoning as deleting a file outright: the permanent step goes last, after the
        // database side has been saved, so a failure leaves the bytes recoverable.
        unitOfWork.TransactionCount.ShouldBe(1);
        coordinator.Deleted.ShouldBe([file]);
        coordinator.SaveCountWhenDeleted.ShouldBe(1);
    }

    // Guessing a file id is not enough: the link is matched on both ids together. Without that, a
    // caller who knew one product could detach a file belonging to another.
    [Fact]
    public async Task AFileAttachedToADifferentProduct_CannotBeDetached()
    {
        var file = NewFile(FileStatusType.Uploaded);
        var someoneElsesLink = Link(file.Id, productId: Guid.NewGuid());

        var linkWrites = new StubWriteRepository<SampleProductFile, Guid>();
        var fileWrites = new StubWriteRepository<FileEntity, Guid>();
        var coordinator = new StubCoordinator();

        var handler = new DetachSampleProductFileCommandHandler(
            new StubReadRepository<SampleProductFile, Guid>(someoneElsesLink),
            linkWrites,
            new StubReadRepository<FileEntity, Guid>(file),
            fileWrites,
            coordinator,
            new StubUnitOfWork());

        await Should.ThrowAsync<IdNotFoundException>(() => handler.Handle(
            new DetachSampleProductFileCommand(ProductId, file.Id), TestContext.Current.CancellationToken));

        linkWrites.HardDeleted.ShouldBeEmpty();
        fileWrites.HardDeleted.ShouldBeEmpty();
        coordinator.Deleted.ShouldBeEmpty();
    }

    private static StubReadRepository<SampleProduct, Guid> Products()
        => new(new SampleProduct { Id = ProductId, SampleProductCategoryId = Guid.NewGuid(), Name = "A sample product", Price = 1m });

    private static SampleProductFile Link(Guid fileId, Guid? productId = null) => new()
    {
        FileEntityId = fileId,
        SampleProductId = productId ?? ProductId,
        FilePurposeId = (int)FilePurposeType.Gallery,
        SortOrder = 0
    };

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
        public List<FileEntity> Deleted { get; } = [];

        public int SaveCount { get; set; }

        public int SaveCountWhenDeleted { get; private set; }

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
        public Task<bool> ConfirmUploadedAsync(FileEntity fileEntity, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
