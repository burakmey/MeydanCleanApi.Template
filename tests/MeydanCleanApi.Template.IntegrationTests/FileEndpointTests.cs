using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MeydanCleanApi.Template.IntegrationTests;

/// <summary>
/// The whole file lifecycle over real HTTP: stage, upload, confirm, link, download.
/// </summary>
/// <remarks>
/// This path was broken for a long time without anyone noticing, because the upload URL pointed at a
/// route that did not exist and every manual check wrote the bytes to disk by hand instead of using
/// it. Each step here goes through the API, so the gap cannot reopen quietly.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class FileEndpointTests(ApiFactory factory)
{
    private const string Payload = "HELLO-12-BYT";

    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { HandleCookies = false });

    [Fact]
    public async Task AFile_CanBeStagedUploadedConfirmedAndDownloadedAgain()
    {
        await SignInAsync();

        var (fileId, uploadUrl) = await StageAsync("public/products");

        var uploaded = await UploadAsync(uploadUrl, Payload);
        uploaded.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var confirmed = await _client.PutAsync($"/api/v1/files/{fileId}/confirm", null, TestContext.Current.CancellationToken);
        confirmed.StatusCode.ShouldBe(HttpStatusCode.OK);

        var downloadUrl = await DownloadUrlOfAsync(fileId);
        var downloaded = await _client.GetAsync(downloadUrl, TestContext.Current.CancellationToken);

        downloaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await downloaded.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe(Payload);
    }

    // The signature covers the operation as well as the path, so a link handed out for reading
    // cannot be turned round and used to overwrite the file it points at.
    [Fact]
    public async Task ADownloadLink_CannotBeUsedToUpload()
    {
        await SignInAsync();
        var (fileId, uploadUrl) = await StageAsync("public/products");
        await UploadAsync(uploadUrl, Payload);
        await _client.PutAsync($"/api/v1/files/{fileId}/confirm", null, TestContext.Current.CancellationToken);

        var downloadUrl = await DownloadUrlOfAsync(fileId);

        var misused = await UploadAsync(downloadUrl, "overwritten");

        misused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ATamperedSignature_IsRefused()
    {
        await SignInAsync();
        var (_, uploadUrl) = await StageAsync("public/products");

        var tampered = uploadUrl[..uploadUrl.LastIndexOf('=')] + "=not-the-real-signature";

        (await UploadAsync(tampered, Payload)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // A staged row has a path but no bytes behind it, so a link would 404 at the moment it is used.
    [Fact]
    public async Task AStagedFileWithNoBytes_HasNoDownloadLink()
    {
        await SignInAsync();
        var (fileId, _) = await StageAsync("public/products");

        var response = await _client.GetAsync($"/api/v1/files/{fileId}/download-url", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeOfAsync(response)).ShouldBe("ERR_FILE_NOT_UPLOADED");
    }

    [Fact]
    public async Task AnUnknownFile_IsReportedAsNotFound()
    {
        await SignInAsync();

        var response = await _client.GetAsync(
            $"/api/v1/files/{Guid.NewGuid()}/download-url", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ErrorCodeOfAsync(response)).ShouldBe("ERR_ID_NOT_FOUND");
    }

    [Fact]
    public async Task StagingAnUpload_RequiresAToken()
    {
        var anonymous = factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync(
            "/api/v1/files/upload-url",
            new { originalFileName = "x.png", contentType = "image/png", sizeInBytes = 12, container = "public/products" },
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // A container the API does not know is refused before anything touches the disk. The stored name
    // is generated too, so a crafted file name cannot decide where the bytes land.
    [Fact]
    public async Task AnUnknownContainer_IsRejected()
    {
        await SignInAsync();

        var response = await _client.PostAsJsonAsync(
            "/api/v1/files/upload-url",
            new { originalFileName = "x.png", contentType = "image/png", sizeInBytes = 12, container = "../escape" },
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ErrorCodeOfAsync(response)).ShouldBe("ERR_VALIDATION");
    }

    private async Task SignInAsync()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = ApiFactory.AdminEmail, password = ApiFactory.AdminPassword },
            TestContext.Current.CancellationToken);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var token = document.RootElement.GetProperty("data").GetProperty("token").GetProperty("accessToken").GetString();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<(Guid FileId, string UploadUrl)> StageAsync(string container)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/files/upload-url",
            new { originalFileName = "photo.png", contentType = "image/png", sizeInBytes = Payload.Length, container },
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var data = document.RootElement.GetProperty("data");

        return (data.GetProperty("fileId").GetGuid(), data.GetProperty("uploadUrl").GetString()!);
    }

    // An explicit binary content type, because a form content type would have the body read as a
    // form and the file saved empty.
    private async Task<HttpResponseMessage> UploadAsync(string url, string payload)
    {
        // Awaited inside the using: returning the task would dispose the content before the request
        // body had been read, and the upload would fail on a closed stream.
        using var content = new StringContent(payload, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        return await _client.PutAsync(url, content, TestContext.Current.CancellationToken);
    }

    private async Task<string> DownloadUrlOfAsync(Guid fileId)
    {
        var response = await _client.GetAsync($"/api/v1/files/{fileId}/download-url", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return document.RootElement.GetProperty("data").GetProperty("url").GetString()!;
    }

    private static async Task<string?> ErrorCodeOfAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return document.RootElement.GetProperty("errorCode").GetString();
    }
}
