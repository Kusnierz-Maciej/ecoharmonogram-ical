using System.Security.Cryptography;
using System.Text;
using EcoHarmonogramCalendar.Api.Infrastructure.Logging;
using EcoHarmonogramCalendar.Api.Infrastructure.Security;
using EcoHarmonogramCalendar.Api.Tests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Tests;

/// <summary>
/// The raw <c>apiKey</c> must never reach a log line; the client id that replaces it must stay the same one the
/// logs have shown since v1.1.1 (first 8 hex chars of SHA-256 of the key as sent).
/// </summary>
public class ApiKeyRedactionTests
{
    private const string Key = "11111111-2222-3333-4444-555555555555";

    private static ApiKeyRedactor Redactor(int length = SecuritySettings.DefaultClientIdLength) =>
        new(Options.Create(new SecuritySettings { ClientIdLength = length }));

    private static string Sha256Hex(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    [Test]
    public async Task ClientId_by_default_is_the_8_char_hash_prefix_logged_since_v1_1_1() =>
        await Assert.That(Redactor().ClientId(Key)).IsEqualTo(Sha256Hex(Key)[..8]);

    [Test]
    public async Task Longer_ClientId_extends_the_default_one()
    {
        var longer = Redactor(16).ClientId(Key);
        await Assert.That(longer.Length).IsEqualTo(16);
        await Assert.That(longer).StartsWith(Redactor().ClientId(Key));
    }

    [Test]
    public async Task ClientId_of_an_empty_key_is_empty() =>
        await Assert.That(Redactor().ClientId("")).IsEqualTo(string.Empty);

    [Test]
    [Arguments("GET /calendar?apiKey=" + Key + "&townName=X", "GET /calendar?apiKey={id}&townName=X")]
    [Arguments("?townName=X&APIKEY=" + Key, "?townName=X&APIKEY={id}")]
    [Arguments("apiKey=" + Key, "apiKey={id}")]
    [Arguments("?xapiKey=" + Key, "?xapiKey=" + Key)]
    [Arguments("no key here", "no key here")]
    public async Task Redact_replaces_only_the_apiKey_value(string input, string expected) =>
        await Assert.That(Redactor().Redact(input)).IsEqualTo(expected.Replace("{id}", Redactor().ClientId(Key)));

    [Test]
    public async Task Redact_hashes_the_decoded_value_like_the_middleware_does() =>
        await Assert.That(Redactor().Redact("?apiKey=a%2Bb")).IsEqualTo("?apiKey=" + Redactor().ClientId("a+b"));

    [Test]
    [Arguments(3)]
    [Arguments(65)]
    public async Task ClientIdLength_outside_4_to_64_fails_validation(int length) =>
        await Assert.That(new SecuritySettingsValidator().Validate(null, new SecuritySettings { ClientIdLength = length }).Failed).IsTrue();

    [Test]
    public async Task Hosting_request_line_is_redacted_in_message_and_values()
    {
        var (capture, logger) = Wrapped(RedactingLogging.HostingCategory);

        // Same shape as ASP.NET Core's "Request starting" entry: the query string is a structured value.
        logger.Log(LogLevel.Information, "Request starting {Method} {Path}{QueryString}", "GET", "/calendar", "?apiKey=" + Key + "&townName=X");

        var entry = capture.Logs.Single();
        await Assert.That(entry.AllText).DoesNotContain(Key);
        await Assert.That(entry.Message).IsEqualTo($"Request starting GET /calendar?apiKey={Redactor().ClientId(Key)}&townName=X");
        await Assert.That(entry.Values.Single(v => v.Key == "{OriginalFormat}").Value)
            .IsEqualTo("Request starting {Method} {Path}{QueryString}");
    }

    [Test]
    public async Task Any_category_is_redacted() =>
        await AssertRedacted("Some.Other.Category", l => l.LogWarning("Odd call {Url}", "http://x/calendar?apiKey=" + Key));

    [Test]
    public async Task Health_probe_request_lines_are_dropped()
    {
        var (capture, logger) = Wrapped(RedactingLogging.HostingCategory);
        logger.Log(LogLevel.Information, "Request starting {Method} {Path}{QueryString}", "GET", "/alive", "");
        logger.Log(LogLevel.Information, "Request starting {Method} {Path}{QueryString}", "GET", "/health", "");
        logger.Log(LogLevel.Information, "Request starting {Method} {Path}{QueryString}", "GET", "/calendar", "");

        await Assert.That(capture.Logs.Count).IsEqualTo(1);
        await Assert.That(capture.Logs.Single().Message).Contains("/calendar");
    }

    [Test]
    public async Task Entries_without_a_key_pass_through_unchanged()
    {
        var (capture, logger) = Wrapped("Any");
        logger.LogInformation("Resolved town '{TownName}' (id={TownId})", "Tarnowskie Góry", 4549);

        var entry = capture.Logs.Single();
        await Assert.That(entry.Message).IsEqualTo("Resolved town 'Tarnowskie Góry' (id=4549)");
        await Assert.That(entry.Values.Single(v => v.Key == "TownId").Value).IsEqualTo(4549);
    }

    private static async Task AssertRedacted(string category, Action<ILogger> log)
    {
        var (capture, logger) = Wrapped(category);
        log(logger);
        await Assert.That(capture.Logs.Single().AllText).DoesNotContain(Key);
        await Assert.That(capture.Logs.Single().Message).Contains("apiKey=" + Redactor().ClientId(Key));
    }

    private static (CapturingLoggerProvider Capture, ILogger Logger) Wrapped(string category)
    {
        var capture = new CapturingLoggerProvider();
        var provider = RedactingLogging.Wrap(capture, Redactor());
        return (capture, provider.CreateLogger(category));
    }
}
