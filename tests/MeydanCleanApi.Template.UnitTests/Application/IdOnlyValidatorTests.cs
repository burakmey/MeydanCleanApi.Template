using FluentValidation;
using MeydanCleanApi.Template.Application.Features.Files.Commands.ConfirmFileUpload;
using MeydanCleanApi.Template.Application.Features.Files.Commands.DeleteFile;
using MeydanCleanApi.Template.Application.Features.Files.Queries.GetFileDownloadUrl;
//#if (IncludeSamples)
using MeydanCleanApi.Template.Application.Features.Samples.Commands.SoftDeleteSampleProduct;
//#endif
using MeydanCleanApi.Template.Domain.Constants;

namespace MeydanCleanApi.Template.UnitTests.Application;

/// <summary>
/// The requests whose only rule is that the identifier is present.
/// </summary>
/// <remarks>
/// They are covered together because the rule and the failure code are the same in each. The point
/// of the test is that an empty Guid is refused before a handler goes looking for it: Guid.Empty is
/// what a missing JSON field binds to, so without the rule it would reach the database and come
/// back as "not found", which says nothing useful to the caller.
/// </remarks>
public sealed class IdOnlyValidatorTests
{
    [Fact]
    public void AnEmptyIdentifier_IsRefusedByEveryOneOfThem()
    {
        CodesFor(new ConfirmFileUploadCommandValidator(), new ConfirmFileUploadCommand(Guid.Empty))
            .ShouldContain(ValidationCodes.IdRequired);

        CodesFor(new DeleteFileCommandValidator(), new DeleteFileCommand(Guid.Empty))
            .ShouldContain(ValidationCodes.IdRequired);

        CodesFor(new GetFileDownloadUrlQueryValidator(), new GetFileDownloadUrlQuery(Guid.Empty))
            .ShouldContain(ValidationCodes.IdRequired);

        //#if (IncludeSamples)
        CodesFor(new SoftDeleteSampleProductCommandValidator(), new SoftDeleteSampleProductCommand(Guid.Empty))
            .ShouldContain(ValidationCodes.IdRequired);
        //#endif
    }

    [Fact]
    public void ARealIdentifier_PassesEveryOneOfThem()
    {
        var id = Guid.NewGuid();

        new ConfirmFileUploadCommandValidator().Validate(new ConfirmFileUploadCommand(id)).IsValid.ShouldBeTrue();
        new DeleteFileCommandValidator().Validate(new DeleteFileCommand(id)).IsValid.ShouldBeTrue();
        new GetFileDownloadUrlQueryValidator().Validate(new GetFileDownloadUrlQuery(id)).IsValid.ShouldBeTrue();
        //#if (IncludeSamples)
        new SoftDeleteSampleProductCommandValidator().Validate(new SoftDeleteSampleProductCommand(id)).IsValid.ShouldBeTrue();
        //#endif
    }

    private static string[] CodesFor<T>(AbstractValidator<T> validator, T request)
        => [.. validator.Validate(request).Errors.Select(error => error.ErrorMessage)];
}
