using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetSchedules;
using Refit;

namespace EcoHarmonogramApiClient;

public interface IEcoHarmonogramApi
{
    [Get("/api/api.php?action=getTowns")]
    Task<GetTownsResponse> GetTownsAsync([Query] GetTownsRequest request, CancellationToken cancellationToken = default);

    [Get("/api/api.php?action=getSchedulePeriods")]
    Task<GetSchedulePeriodsResponse> GetSchedulePeriodsAsync([Query] GetSchedulePeriodsRequest request, CancellationToken cancellationToken = default);

    [Get("/api/api.php?action=getStreets")]
    Task<GetStreetsResponse> GetStreetsAsync([Query] GetStreetsRequest request, CancellationToken cancellationToken = default);

    [Get("/api/api.php?action=getSchedules")]
    Task<GetSchedulesResponse> GetSchedulesAsync([Query] GetSchedulesRequest request, CancellationToken cancellationToken = default);
}
