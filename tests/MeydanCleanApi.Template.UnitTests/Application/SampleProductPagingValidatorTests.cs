using FluentValidation;
using MeydanCleanApi.Template.Application.Common.Constants;
using MeydanCleanApi.Template.Application.Features.Samples.Queries.GetSampleProductsPaged;
using MeydanCleanApi.Template.Domain.Constants;

namespace MeydanCleanApi.Template.UnitTests.Application;

/// <summary>
/// The same page bounds as <see cref="PagingValidatorTests"/>, on the sample feature's paged query.
/// </summary>
/// <remarks>
/// Kept in its own file rather than alongside the other paged query, because this one leaves with
/// the sample feature when a project is created without it. Covered separately all the same: the
/// rules are declared per query, so one query having them says nothing about another.
/// </remarks>
public sealed class SampleProductPagingValidatorTests
{
    private readonly GetSampleProductsPagedQueryValidator _products = new();

    [Fact]
    public void AnOrdinaryPageRequest_Passes()
    {
        _products.Validate(Products()).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void APageNumberBelowTheFirstPage_IsRefused(int pageNumber)
    {
        CodesFor(Products(pageNumber: pageNumber)).ShouldContain(ValidationCodes.PageNumberInvalid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void APageSizeOfNothing_IsRefused(int pageSize)
    {
        CodesFor(Products(pageSize: pageSize)).ShouldContain(ValidationCodes.PageSizeInvalid);
    }

    [Fact]
    public void APageSizeBeyondTheCap_IsRefused()
    {
        var tooMany = PaginationConstants.MaxPageSize + 1;

        CodesFor(Products(pageSize: tooMany)).ShouldContain(ValidationCodes.PageSizeInvalid);
    }

    [Fact]
    public void APageSizeExactlyAtTheCap_Passes()
    {
        _products.Validate(Products(pageSize: PaginationConstants.MaxPageSize)).IsValid.ShouldBeTrue();
    }

    private static GetSampleProductsPagedQuery Products(int pageNumber = 1, int pageSize = 10)
        => new(pageNumber, pageSize);

    private string[] CodesFor(GetSampleProductsPagedQuery request)
        => [.. ((IValidator<GetSampleProductsPagedQuery>)_products).Validate(request).Errors.Select(error => error.ErrorMessage)];
}
