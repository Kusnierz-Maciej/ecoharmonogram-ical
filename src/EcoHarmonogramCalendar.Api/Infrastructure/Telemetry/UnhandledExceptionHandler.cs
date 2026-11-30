using Microsoft.AspNetCore.Diagnostics;
using Refit;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;

/// <summary>
/// Last stop for exceptions: ecoharmonogram.pl failures (error status, network, timeout) become a 502 problem with
/// one warning line; anything else is marked on the span and left to the default handler (500 problem, error log).
/// </summary>
internal sealed class UnhandledExceptionHandler(ILogger<UnhandledExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (httpContext.RequestAborted.IsCancellationRequested)
            return true; // the client went away; nothing to answer

        if (exception is ApiException or HttpRequestException or TaskCanceledException)
        {
            var detail = exception is ApiException api
                ? $"ecoharmonogram.pl answered {(int)api.StatusCode} {api.StatusCode}."
                : "ecoharmonogram.pl could not be reached.";

            logger.LogWarning("Upstream failure: {Detail} ({ExceptionType}: {ExceptionMessage})",
                detail, exception.GetType().Name, exception.Message);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.UpstreamError, detail);

            await TypedResults.Problem(detail: detail, statusCode: StatusCodes.Status502BadGateway)
                .ExecuteAsync(httpContext);
            return true;
        }

        EcoTelemetry.Fail(EcoTelemetry.Outcomes.Error, exception.GetType().Name);
        return false;
    }
}
