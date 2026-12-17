using System.Net;
using AemPlatformWellSync.Models;
using AemPlatformWellSync.Services;
using Microsoft.Extensions.Options;

namespace AemPlatformWellSync.Tests.Services;

public class PlatformWellApiServiceTests
{
    private readonly StubHttpHandler _http = new() { Body = "[]" };

    private PlatformWellApiService CreateService(string path = "/api/PlatformWell/GetPlatformWellActual") =>
        new(_http.CreateClient(), Options.Create(TestData.ApiSettings(path)));

    [Theory]
    [InlineData("/api/PlatformWell/GetPlatformWellActual")]
    [InlineData("/api/PlatformWell/GetPlatformWellDummy")]
    public async Task Request_UsesConfiguredPathAndBearerToken(string path)
    {
        await CreateService(path).GetPlatformWellsAsync("token-123");

        var request = Assert.Single(_http.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("http://aem.test" + path, request.Url);
        Assert.Equal("Bearer token-123", request.Authorization);
    }

    [Fact]
    public async Task Response_IsMappedToPlatformsWithNestedWells()
    {
        _http.Body = """
            [{"id":11,"uniqueName":"Platform1","latitude":1.012,"longitude":0.1231,
              "createdAt":"2010-01-12T01:10:24","updatedAt":"2010-01-15T01:14:57",
              "well":[{"id":1,"platformId":11,"uniqueName":"Well11","latitude":37.06257,"longitude":18.406885,
                       "createdAt":"2010-01-12T01:10:24","updatedAt":"2010-01-15T01:14:57"}]}]
            """;

        var platform = Assert.Single(await CreateService().GetPlatformWellsAsync("t"))!;

        Assert.Equal(11, platform.Id);
        Assert.Equal("Platform1", platform.UniqueName);
        Assert.Equal(1.012, platform.Latitude);
        Assert.Equal(0.1231, platform.Longitude);
        Assert.Equal(TestData.CreatedAt, platform.CreatedAt);
        Assert.Equal(TestData.UpdatedAt, platform.UpdatedAt);

        var well = Assert.Single(platform.Wells!)!;
        Assert.Equal(1, well.Id);
        Assert.Equal(11, well.PlatformId);
        Assert.Equal("Well11", well.UniqueName);
        Assert.Equal(37.06257, well.Latitude);
        Assert.Equal(18.406885, well.Longitude);
        Assert.Equal(TestData.CreatedAt, well.CreatedAt);
        Assert.Equal(TestData.UpdatedAt, well.UpdatedAt);
    }

    [Fact]
    public async Task MissingKeys_BecomeNull_AndNewKeysAreIgnored()
    {
        _http.Body = """[{"id":11,"status":"ACTIVE","owner":{"tags":[1,2]},"well":[{"id":1,"depth":99.5}]},{"id":12}]""";

        var platforms = await CreateService().GetPlatformWellsAsync("t");

        Assert.Equal(2, platforms.Count);
        Assert.Equal(11, platforms[0]!.Id);
        Assert.Null(platforms[0]!.UniqueName);
        Assert.Null(platforms[0]!.CreatedAt);
        var well = Assert.Single(platforms[0]!.Wells!)!;
        Assert.Equal(1, well.Id);
        Assert.Null(well.PlatformId);
        Assert.Null(platforms[1]!.Wells); // no "well" key at all
    }

    [Fact]
    public async Task ErrorStatus_Throws()
    {
        _http.StatusCode = HttpStatusCode.InternalServerError;

        var ex = await Assert.ThrowsAsync<AemApiException>(() => CreateService().GetPlatformWellsAsync("t"));

        Assert.Equal("GetPlatformWell failed: HTTP 500 Internal Server Error.", ex.Message);
    }
}
