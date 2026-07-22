using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetSchedules;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;
using NSubstitute;

namespace EcoHarmonogramCalendar.Api.Tests.Fakes;

/// <summary>
/// Canned responses describing one valid address (Testowo / Testowa 1) with an
/// active schedule period spanning the current year, used to drive happy-path tests.
/// Configures an NSubstitute mock of <see cref="IEcoHarmonogramApi"/>.
/// </summary>
public static class SampleData
{
    public const string TownName = "Testowo";
    public const string StreetName = "Testowa";
    public const string HouseNumber = "1";
    public const int TownId = 100;
    public const int SchedulePeriodId = 200;
    public const int StreetId = 300;

    private static readonly int Year = DateTime.Now.Year;

    public static void ConfigureHappyPath(IEcoHarmonogramApi api)
    {
        api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse
            {
                Towns =
                [
                    new Town { Id = TownId, Name = TownName, District = TownName, Province = "Testowo" }
                ]
            });

        api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods =
                [
                    new SchedulePeriod
                    {
                        Id = SchedulePeriodId,
                        StartDate = $"{Year}-01-01",
                        EndDate = $"{Year}-12-31",
                        ChangeDate = $"{Year}-01-01 00:00:00"
                    }
                ]
            });

        api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Streets =
                [
                    new Street { Id = StreetId, Name = StreetName, Numbers = HouseNumber }
                ]
            });

        api.GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulesResponse
            {
                ScheduleDescription =
                [
                    new ScheduleDescription { Id = 1, Name = "BIO" },
                    new ScheduleDescription { Id = 2, Name = "ODPADY SEGREGOWANE" },
                    new ScheduleDescription { Id = 3, Name = "TERMIN PŁATNOŚCI" }
                ],
                Schedules =
                [
                    new Schedule { Id = 10, Year = Year, Month = 1, DaysRaw = "8;22", ScheduleDescriptionId = 1 },
                    new Schedule { Id = 11, Year = Year, Month = 1, DaysRaw = "16", ScheduleDescriptionId = 2 },
                    new Schedule { Id = 12, Year = Year, Month = 1, DaysRaw = "10", ScheduleDescriptionId = 3 }
                ]
            });
    }
}
