using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetSchedules;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace EcoHarmonogramCalendar.Api.Tests;

/// <summary>
/// Unit tests for the calendar query <see cref="Handler"/> in isolation:
/// the upstream <see cref="IEcoHarmonogramApi"/> is mocked, the real validator is used,
/// and no HTTP pipeline or DI container is involved.
/// </summary>
public class HandlerTests
{
    private const string TownName = "Testowo";
    private const string StreetName = "Testowa";
    private const string HouseNumber = "1";
    private const int TownId = 100;
    private const int PeriodId = 200;
    private const int StreetId = 300;

    private static readonly int Year = DateTime.Now.Year;

    private readonly IEcoHarmonogramApi _api = Substitute.For<IEcoHarmonogramApi>();

    private Handler CreateHandler() =>
        new(NullLogger<Handler>.Instance, new RequestValidator(), _api);

    private static Request ValidRequest(string? exclude = null) => new()
    {
        TownName = TownName,
        StreetName = StreetName,
        HouseNumber = HouseNumber,
        Exclude = exclude
    };

    private void ConfigureHappyPath()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = TownId, Name = TownName }] });

        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods =
                [
                    new SchedulePeriod
                    {
                        Id = PeriodId,
                        StartDate = $"{Year}-01-01",
                        EndDate = $"{Year}-12-31",
                        ChangeDate = $"{Year}-01-01 00:00:00"
                    }
                ]
            });

        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse { Streets = [new Street { Id = StreetId, Name = StreetName }] });

        _api.GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulesResponse
            {
                ScheduleDescription =
                [
                    new ScheduleDescription { Id = 1, Name = "BIO" },
                    new ScheduleDescription { Id = 2, Name = "ODPADY SEGREGOWANE" }
                ],
                Schedules =
                [
                    new Schedule { Id = 10, Year = Year, Month = 1, DaysRaw = "8;22", ScheduleDescriptionId = 1 },
                    new Schedule { Id = 11, Year = Year, Month = 1, DaysRaw = "16", ScheduleDescriptionId = 2 }
                ]
            });
    }

    [Test]
    public async Task Missing_required_fields_returns_ValidationFailed()
    {
        var result = await CreateHandler().Handle(new Request());

        var failed = await Assert.That(result).IsTypeOf<QueryResult.ValidationFailed>();
        await Assert.That(failed!.Errors).ContainsKey(nameof(Request.TownName));
        await Assert.That(failed.Errors).ContainsKey(nameof(Request.StreetName));
        await Assert.That(failed.Errors).ContainsKey(nameof(Request.HouseNumber));
    }

    [Test]
    public async Task No_matching_town_returns_NotFound()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse());

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No town found");
    }

    [Test]
    public async Task Multiple_matching_towns_returns_NotFound()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse
            {
                Towns = [new Town { Id = 1, Name = TownName }, new Town { Id = 2, Name = TownName }]
            });

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("Multiple towns");
    }

    [Test]
    public async Task No_active_schedule_period_returns_NotFound()
    {
        ConfigureHappyPath();
        // Period entirely in the past -> not active today.
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods =
                [
                    new SchedulePeriod
                    {
                        Id = PeriodId,
                        StartDate = "2000-01-01",
                        EndDate = "2000-12-31",
                        ChangeDate = "2000-01-01 00:00:00"
                    }
                ]
            });

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No active schedule period");
    }

    [Test]
    public async Task No_matching_street_returns_NotFound()
    {
        ConfigureHappyPath();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse());

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No street found");
    }

    [Test]
    public async Task Multiple_matching_streets_returns_NotFound()
    {
        ConfigureHappyPath();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Streets = [new Street { Id = 1, Name = StreetName }, new Street { Id = 2, Name = StreetName }]
            });

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("Multiple streets");
    }

    [Test]
    public async Task Happy_path_returns_Success_with_expanded_ordered_entries()
    {
        ConfigureHappyPath();

        var result = await CreateHandler().Handle(ValidRequest());

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        // "8;22" -> 2 BIO, "16" -> 1 segregated = 3 entries.
        await Assert.That(success!.Entries.Count).IsEqualTo(3);
        // Ordered by date.
        await Assert.That(success.Entries.Select(e => e.Date).ToList())
            .IsEquivalentTo(new[]
            {
                new DateOnly(Year, 1, 8),
                new DateOnly(Year, 1, 16),
                new DateOnly(Year, 1, 22)
            });
        await Assert.That(success.Entries.First(e => e.Date.Day == 16).Title).IsEqualTo("ODPADY SEGREGOWANE");
    }

    [Test]
    public async Task Exclude_filters_named_types_case_insensitively()
    {
        ConfigureHappyPath();

        var result = await CreateHandler().Handle(ValidRequest(exclude: "bio"));

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        // BIO excluded (case-insensitively) -> only the single segregated entry remains.
        await Assert.That(success!.Entries.Count).IsEqualTo(1);
        await Assert.That(success.Entries.All(e => e.Title == "ODPADY SEGREGOWANE")).IsTrue();
    }

    [Test]
    public async Task Newest_active_period_is_chosen_when_multiple_overlap()
    {
        ConfigureHappyPath();
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods =
                [
                    new SchedulePeriod { Id = 1, StartDate = $"{Year}-01-01", EndDate = $"{Year}-12-31", ChangeDate = $"{Year}-01-01 00:00:00" },
                    new SchedulePeriod { Id = 2, StartDate = $"{Year}-01-01", EndDate = $"{Year}-12-31", ChangeDate = $"{Year}-06-01 00:00:00" }
                ]
            });

        await CreateHandler().Handle(ValidRequest());

        // Period id 2 has the newest ChangeDate, so streets must be queried with it.
        await _api.Received().GetStreetsAsync(
            Arg.Is<GetStreetsRequest>(r => r != null && r.SchedulePeriodId == 2),
            Arg.Any<CancellationToken>());
    }
}
