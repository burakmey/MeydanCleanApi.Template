using FluentValidation;
using MeydanCleanApi.Template.Application.Common.Models.FileStorage;
using MeydanCleanApi.Template.Application.Features.Samples.Commands.AttachSampleProductFile;
using MeydanCleanApi.Template.Application.Features.Samples.Commands.CreateSampleProduct;
using MeydanCleanApi.Template.Application.Features.Samples.Commands.DetachSampleProductFile;
using MeydanCleanApi.Template.Domain.Constants;
using MeydanCleanApi.Template.Domain.Enums;

namespace MeydanCleanApi.Template.UnitTests.Application;

/// <summary>
/// The rules on the sample feature, which is the worked example a new project copies.
/// </summary>
/// <remarks>
/// These are the ones most likely to be imitated, so the rules they demonstrate are worth holding
/// still: an identifier that must be present, an enum that must be a value the code knows, a length
/// that must be bounded, and an optional block that only applies when it is supplied.
/// </remarks>
public sealed class SampleProductValidatorTests
{
    private readonly CreateSampleProductCommandValidator _create = new();
    private readonly AttachSampleProductFileCommandValidator _attach = new();
    private readonly DetachSampleProductFileCommandValidator _detach = new();

    [Fact]
    public void AWellFormedCreate_Passes()
    {
        _create.Validate(Create()).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ACreateWithNoCategory_IsRefused()
    {
        CodesFor(_create, Create(categoryId: Guid.Empty)).ShouldContain(ValidationCodes.CategoryRequired);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ACreateWithNoName_IsRefused(string name)
    {
        CodesFor(_create, Create(name: name)).ShouldContain(ValidationCodes.NameRequired);
    }

    [Fact]
    public void ACreateWithAnOverlongName_IsRefused()
    {
        var tooLong = new string('a', ValidationConstants.MaxNameLength + 1);

        CodesFor(_create, Create(name: tooLong)).ShouldContain(ValidationCodes.NameMaxLength);
    }

    [Fact]
    public void ANameExactlyAtTheLimit_Passes()
    {
        var atLimit = new string('a', ValidationConstants.MaxNameLength);

        _create.Validate(Create(name: atLimit)).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ANegativePrice_IsRefused()
    {
        CodesFor(_create, Create(price: -0.01m)).ShouldContain(ValidationCodes.PriceInvalid);
    }

    // The floor is one cent, not zero: this template does not allow a free product. Worth pinning
    // down, because it is a business rule rather than an obvious one, and a project that wants free
    // items has to change MinPrice deliberately.
    [Fact]
    public void APriceOfZero_IsRefused()
    {
        CodesFor(_create, Create(price: 0m)).ShouldContain(ValidationCodes.PriceInvalid);
    }

    [Fact]
    public void APriceExactlyAtTheFloor_Passes()
    {
        _create.Validate(Create(price: ValidationConstants.MinPrice)).IsValid.ShouldBeTrue();
    }

    // The file block is optional, so its rules must not fire when it is absent. A rule that applied
    // unconditionally would make every product need a file.
    [Fact]
    public void ACreateWithNoFile_PassesWithoutFileRules()
    {
        var result = _create.Validate(Create(file: null));

        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ACreateWhoseFileHasNoName_IsRefused()
    {
        var file = new FileUploadModel { OriginalFileName = string.Empty, ContentType = "image/png", SizeInBytes = 10 };

        CodesFor(_create, Create(file: file)).ShouldContain(ValidationCodes.FileNameRequired);
    }

    [Fact]
    public void ACreateWhoseFileIsEmpty_IsRefused()
    {
        var file = new FileUploadModel { OriginalFileName = "x.png", ContentType = "image/png", SizeInBytes = 0 };

        CodesFor(_create, Create(file: file)).ShouldContain(ValidationCodes.FileSizeInvalid);
    }

    [Fact]
    public void AWellFormedAttach_Passes()
    {
        _attach.Validate(Attach()).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void AnAttachMissingEitherIdentifier_IsRefused()
    {
        CodesFor(_attach, Attach(productId: Guid.Empty)).ShouldContain(ValidationCodes.IdRequired);
        CodesFor(_attach, Attach(fileId: Guid.Empty)).ShouldContain(ValidationCodes.IdRequired);
    }

    // The purpose arrives as a number, so a caller can send one no enum member uses. Without this
    // the row would store a value that no lookup row matches.
    [Fact]
    public void AnAttachWithAPurposeThatDoesNotExist_IsRefused()
    {
        CodesFor(_attach, Attach(purpose: (FilePurposeType)999)).ShouldContain(ValidationCodes.FilePurposeInvalid);
    }

    [Fact]
    public void AnAttachWithANegativeSortOrder_IsRefused()
    {
        CodesFor(_attach, Attach(sortOrder: -1)).ShouldContain(ValidationCodes.SortOrderInvalid);
    }

    [Fact]
    public void ADetachMissingEitherIdentifier_IsRefused()
    {
        CodesFor(_detach, new DetachSampleProductFileCommand(Guid.Empty, Guid.NewGuid()))
            .ShouldContain(ValidationCodes.IdRequired);

        CodesFor(_detach, new DetachSampleProductFileCommand(Guid.NewGuid(), Guid.Empty))
            .ShouldContain(ValidationCodes.IdRequired);
    }

    [Fact]
    public void AWellFormedDetach_Passes()
    {
        _detach.Validate(new DetachSampleProductFileCommand(Guid.NewGuid(), Guid.NewGuid())).IsValid.ShouldBeTrue();
    }

    private static CreateSampleProductCommand Create(
        Guid? categoryId = null,
        string name = "A sample product",
        decimal price = 9.99m,
        FileUploadModel? file = null)
        => new(categoryId ?? Guid.NewGuid(), name, price, file);

    private static AttachSampleProductFileCommand Attach(
        Guid? productId = null,
        Guid? fileId = null,
        FilePurposeType purpose = FilePurposeType.Gallery,
        int sortOrder = 0)
        => new(productId ?? Guid.NewGuid(), fileId ?? Guid.NewGuid(), purpose, sortOrder);

    private static string[] CodesFor<T>(AbstractValidator<T> validator, T request)
        => [.. validator.Validate(request).Errors.Select(error => error.ErrorMessage)];
}
