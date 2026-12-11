using EcoHarmonogramApiClient;
using Microsoft.AspNetCore.Diagnostics;
using Polly.Timeout;
using Refit;

namespace EcoHarmonogramIcal.Infrastructure.Telemetry;

/// <summary>
/// Last stop for exceptions: ecoharmonogram.pl failures (error status, empty or unreadable body, network, timeout)
/// become a 502 problem with one warning line; anything else is marked on the span and left to the default handler
/// (500 problem, error log).
/// </summary>
internal sealed class UnhandledExceptionHandler(ILogger<UnhandledExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (httpContext.RequestAborted.IsCancellationRequested)
            return true; // the client went away; nothing to answer

        // Refit 13 wraps whatever the HTTP pipeline throws (network, timeout, our EmptyResponseHandler) in an
        // ApiRequestException, which is not an ApiException: classify by the cause.
        var cause = exception is ApiRequestException { InnerException: { } inner } ? inner : exception;

        // TimeoutRejectedException: the client's last attempt timed out (EcoHarmonogramResilience).
        if (cause is EcoHarmonogramEmptyResponseException or ApiExceptionBase or HttpRequestException
            or TaskCanceledException or TimeoutRejectedException)
        {
            var detail = cause switch
            {
                EcoHarmonogramEmptyResponseException empty => empty.Message,
                // A 2xx ApiException is Refit failing to read the body: the payload changed shape.
                ApiException { StatusCode: >= System.Net.HttpStatusCode.OK and < System.Net.HttpStatusCode.MultipleChoices } => "ecoharmonogram.pl returned a response that could not be read.",
                ApiException api => $"ecoharmonogram.pl answered {(int)api.StatusCode} {api.StatusCode}.",
                _ => "ecoharmonogram.pl could not be reached.",
            };

            logger.LogWarning("Upstream failure: {Detail} ({ExceptionType}: {ExceptionMessage})",
                detail, cause.GetType().Name, cause.Message);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.UpstreamError, detail);

            await TypedResults.Problem(detail: detail, statusCode: StatusCodes.Status502BadGateway)
                .ExecuteAsync(httpContext);
            return true;
        }

        EcoTelemetry.Fail(EcoTelemetry.Outcomes.Error, exception.GetType().Name);
        return false;
    }
}
