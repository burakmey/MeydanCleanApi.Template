using FluentValidation;
using MeydanCleanApi.Template.Application.Common.Constants;
using MeydanCleanApi.Template.Application.Features.Files.Queries.GetFilesPaged;
using MeydanCleanApi.Template.Domain.Constants;

namespace MeydanCleanApi.Template.UnitTests.Application;

/// <summary>
/// The bounds on a page request.
/// </summary>
/// <remarks>
/// The page size is the one that matters: without an upper bound a caller asks for a million rows
/// and the database obliges, so the cap is what keeps one request from taking the API down.
/// The sample feature's own paged query is covered in
/// <c>SampleProductPagingValidatorTests</c>, which leaves with the sample feature.
/// </remarks>
public sealed class PagingValidatorTests
{
    private readonly GetFilesPagedQueryValidator _files = new();

    [Fact]
    public void AnOrdinaryPageRequest_Passes()
    {
        _files.Validate(Files()).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void APageNumberBelowTheFirstPage_IsRefused(int pageNumber)
    {
        CodesFor(_files, Files(pageNumber: pageNumber)).ShouldContain(ValidationCodes.PageNumberInvalid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void APageSizeOfNothing_IsRefused(int pageSize)
    {
        CodesFor(_files, Files(pageSize: pageSize)).ShouldContain(ValidationCodes.PageSizeInvalid);
    }

    [Fact]
    public void APageSizeBeyondTheCap_IsRefused()
    {
        var tooMany = PaginationConstants.MaxPageSize + 1;

        CodesFor(_files, Files(pageSize: tooMany)).ShouldContain(ValidationCodes.PageSizeInvalid);
    }

    [Fact]
    public void APageSizeExactlyAtTheCap_Passes()
    {
        _files.Validate(Files(pageSize: PaginationConstants.MaxPageSize)).IsValid.ShouldBeTrue();
    }

    // The search term reaches a LIKE pattern, so its length is capped before it gets there.
    [Fact]
    public void ASearchTermLongerThanTheLimit_IsRefused()
    {
        var tooLong = new string('a', ValidationConstants.MaxNameLength + 1);

        CodesFor(_files, Files(searchTerm: tooLong)).ShouldContain(ValidationCodes.SearchTermTooLong);
    }

    [Fact]
    public void NoSearchTermAtAll_Passes()
    {
        _files.Validate(Files(searchTerm: null)).IsValid.ShouldBeTrue();
    }

    private static GetFilesPagedQuery Files(int pageNumber = 1, int pageSize = 10, string? searchTerm = null)
        => new(pageNumber, pageSize, SearchTerm: searchTerm);

    private static string[] CodesFor<T>(AbstractValidator<T> validator, T request)
        => [.. validator.Validate(request).Errors.Select(error => error.ErrorMessage)];
}
