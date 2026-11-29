using FluentValidation;
using MeydanCleanApi.Template.Domain.Constants;

namespace MeydanCleanApi.Template.Application.Features.Files.Queries.GetFileDownloadUrl;

/// <summary>
/// FluentValidation rules for <see cref="GetFileDownloadUrlQuery"/>.
/// </summary>
public sealed class GetFileDownloadUrlQueryValidator : AbstractValidator<GetFileDownloadUrlQuery>
{
    /// <summary>
    /// Initializes validation rules for requesting a download link.
    /// </summary>
    public GetFileDownloadUrlQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithMessage(ValidationCodes.IdRequired);
    }
}
