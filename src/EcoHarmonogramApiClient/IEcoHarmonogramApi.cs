using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetSchedules;
using Refit;

namespace EcoHarmonogramApiClient;

/// <summary>
/// The legacy ecoharmonogram.pl API (<c>/api/api.php?action=…</c>), everything as GET. Undocumented by the vendor:
/// what it really does is in docs/API-NOTES.md, and the behaviour our code relies on is pinned by the live contract
/// tests (EcoHarmonogramApiClient.Tests/Live).
/// </summary>
/// <remarks>
/// Every answer is 200 text/html with a UTF-8 BOM. The API's only error signal is an empty body, which
/// <see cref="EmptyResponseHandler"/> raises as <see cref="EcoHarmonogramEmptyResponseException"/> (Refit wraps it in
/// <c>ApiRequestException</c>). The mobile app's newer API is described in docs/APP-API.md (not used).
/// </remarks>
public interface IEcoHarmonogramApi
{
    /// <summary>Towns by name: fuzzy (substring, case- and diacritics-insensitive). Empty name = all ~7,000 towns (1.3 MB).</summary>
    [Get("/api/api.php?action=getTowns")]
    Task<GetTownsResponse> GetTownsAsync([Query] GetTownsRequest request, CancellationToken cancellationToken = default);

    /// <summary>A town's schedule periods (in practice one per calendar year).</summary>
    [Get("/api/api.php?action=getSchedulePeriods")]
    Task<GetSchedulePeriodsResponse> GetSchedulePeriodsAsync([Query] GetSchedulePeriodsRequest request, CancellationToken cancellationToken = default);

    /// <summary>Street entries for a name and house number; one per street, number set and property type.</summary>
    [Get("/api/api.php?action=getStreets")]
    Task<GetStreetsResponse> GetStreetsAsync([Query] GetStreetsRequest request, CancellationToken cancellationToken = default);

    /// <summary>The collection schedule of one street entry: rows per waste type and month, plus the waste types.</summary>
    [Get("/api/api.php?action=getSchedules")]
    Task<GetSchedulesResponse> GetSchedulesAsync([Query] GetSchedulesRequest request, CancellationToken cancellationToken = default);
}
