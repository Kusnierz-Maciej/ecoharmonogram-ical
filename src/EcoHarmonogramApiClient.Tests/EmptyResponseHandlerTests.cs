using System.Net;
using System.Text;

namespace EcoHarmonogramApiClient.Tests;

/// <summary>
/// Offline: api.php's only error signal is a 200 whose body is just a UTF-8 BOM (docs/API-NOTES.md, "Errors");
/// <see cref="EmptyResponseHandler"/> turns it into a named exception and passes everything else through unchanged.
/// </summary>
public class EmptyResponseHandlerTests
{
    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    private static HttpClient Client(HttpStatusCode status, byte[] body) =>
        new(new EmptyResponseHandler { InnerHandler = new Stub(status, body) })
        {
            BaseAddress = new Uri("https://www.ecoharmonogram.pl/"),
        };

    [Test]
    public async Task Bom_only_200_throws_naming_the_action()
    {
        var client = Client(HttpStatusCode.OK, Bom);

        var ex = await Assert.ThrowsAsync<EcoHarmonogramEmptyResponseException>(() =>
            client.GetAsync("api/api.php?action=getStreets&townId=1"));

        await Assert.That(ex!.Action).IsEqualTo("getStreets");
        await Assert.That(ex.Message).Contains("empty response to getStreets");
    }

    [Test]
    [Arguments(new byte[0])]
    [Arguments(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'\n' })]
    [Arguments(new byte[] { (byte)' ', (byte)'\r', (byte)'\n' })]
    public async Task Empty_or_whitespace_bodies_count_as_empty(byte[] body) =>
        await Assert.That(EmptyResponseHandler.IsEmpty(body)).IsTrue();

    [Test]
    public async Task Json_body_with_bom_passes_through_unchanged()
    {
        // getSchedules with lng=en puts a newline after the BOM: still a normal answer.
        byte[] body = [.. Bom, .. "\n{\"towns\":[]}"u8.ToArray()];
        var client = Client(HttpStatusCode.OK, body);

        var response = await client.GetAsync("api/api.php?action=getTowns&townName=x");

        await Assert.That(await response.Content.ReadAsByteArrayAsync()).IsEquivalentTo(body);
        await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("text/html");
    }

    [Test]
    public async Task Error_status_is_left_to_refit()
    {
        var client = Client(HttpStatusCode.ServiceUnavailable, []);

        var response = await client.GetAsync("api/api.php?action=getTowns");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
    }

    private sealed class Stub(HttpStatusCode status, byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new ByteArrayContent(body);
            content.Headers.ContentType = new("text/html") { CharSet = "UTF-8" };
            return Task.FromResult(new HttpResponseMessage(status) { Content = content, RequestMessage = request });
        }
    }
}
