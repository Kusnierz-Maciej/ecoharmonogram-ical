using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetSchedules;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;
using FluentValidation;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;

internal class Handler
{
    private static readonly StringComparer CultureIgnoreCase = StringComparer.CurrentCultureIgnoreCase;

    private readonly ILogger<Handler> _logger;
    private readonly IValidator<Request> _validator;
    private readonly IEcoHarmonogramApi _api;

    public Handler(ILogger<Handler> logger, IValidator<Request> validator, IEcoHarmonogramApi api)
    {
        _logger = logger;
        _validator = validator;
        _api = api;
    }

    public async Task<QueryResult> Handle(Request request, CancellationToken cancellationToken = default)
    {
        var validationResult = await _validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.ValidationFailed, "Missing required parameters.");
            return new QueryResult.ValidationFailed(validationResult.ToDictionary());
        }

        // Step 1: Find town
        GetTownsResponse townsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Town))
            townsResponse = await _api.GetTownsAsync(new() { TownName = request.TownName! }, cancellationToken);

        var matchingTowns = townsResponse.Towns
            .Where(t => CultureIgnoreCase.Equals(t.Name, request.TownName))
            .ToList();

        switch (matchingTowns.Count)
        {
            case 0:
                _logger.LogWarning("No town found with name '{TownName}'", request.TownName);
                EcoTelemetry.Fail(EcoTelemetry.Outcomes.TownNotFound, "No matching town.");
                return new QueryResult.NotFound($"No town found with name '{request.TownName}'.");
            case > 1:
                _logger.LogWarning("Multiple towns found with name '{TownName}'", request.TownName);
                EcoTelemetry.Fail(EcoTelemetry.Outcomes.TownAmbiguous, "More than one matching town.");
                return new QueryResult.NotFound($"Multiple towns found with name '{request.TownName}'. Please be more specific.");
        }

        var town = matchingTowns.Single();
        _logger.LogInformation("Resolved town '{TownName}' (id={TownId})", town.Name, town.Id);
        EcoTelemetry.Tag(EcoTelemetry.Tags.TownId, town.Id);

        // Step 2: Get active schedule period
        GetSchedulePeriodsResponse periodsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Period))
            periodsResponse = await _api.GetSchedulePeriodsAsync(new() { TownId = town.Id }, cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.Now);

        var period = periodsResponse.SchedulePeriods
            .Where(p => DateOnly.Parse(p.StartDate) <= today && DateOnly.Parse(p.EndDate) >= today)
            .OrderByDescending(p => DateTime.Parse(p.ChangeDate))
            .FirstOrDefault();

        if (period is null)
        {
            _logger.LogWarning("No active schedule period found for town '{TownName}' on {Today}", town.Name, today);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.NoActivePeriod, "No schedule period covers today.");
            return new QueryResult.NotFound("No active schedule period found for the current date.");
        }

        _logger.LogInformation("Using schedule period {PeriodId} ({Start}–{End})", period.Id, period.StartDate, period.EndDate);
        EcoTelemetry.Tag(EcoTelemetry.Tags.PeriodId, period.Id);

        // Step 3: Get street
        GetStreetsResponse streetsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Street))
            streetsResponse = await _api.GetStreetsAsync(new()
            {
                TownId = town.Id,
                SchedulePeriodId = period.Id,
                StreetName = request.StreetName!,
                Number = request.HouseNumber!
            }, cancellationToken);

        if (streetsResponse.Streets.Count == 0)
        {
            _logger.LogWarning("No street found matching '{StreetName} {HouseNumber}'", request.StreetName, request.HouseNumber);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.StreetNotFound, "No matching street.");
            return new QueryResult.NotFound($"No street found matching '{request.StreetName} {request.HouseNumber}'.");
        }
        if (streetsResponse.Streets.Count > 1)
        {
            _logger.LogWarning("Multiple streets found matching '{StreetName} {HouseNumber}'", request.StreetName, request.HouseNumber);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.StreetAmbiguous, "More than one matching street.");
            return new QueryResult.NotFound($"Multiple streets found matching '{request.StreetName} {request.HouseNumber}'. Please be more specific.");
        }

        var street = streetsResponse.Streets.Single();
        _logger.LogInformation("Resolved street '{StreetName}' (id={StreetId})", street.Name, street.Id);
        EcoTelemetry.Tag(EcoTelemetry.Tags.StreetId, street.Id);

        // Step 4: Get schedules and map to ScheduleEntry
        GetSchedulesResponse schedulesResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Schedules))
            schedulesResponse = await _api.GetSchedulesAsync(new()
            {
                StreetId = street.Id,
                SchedulePeriodId = period.Id
            }, cancellationToken);

        var excludedNames = (request.Exclude ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(CultureIgnoreCase);

        var descriptionById = schedulesResponse.ScheduleDescription.ToDictionary(d => d.Id);

        var entries = schedulesResponse.Schedules
            .Where(schedule => descriptionById.TryGetValue(schedule.ScheduleDescriptionId, out var description)
                               && !excludedNames.Contains(description.Name))
            .SelectMany(schedule =>
            {
                var description = descriptionById[schedule.ScheduleDescriptionId];
                return schedule.Days
                    .Select(day => new ScheduleEntry(
                        new DateOnly(schedule.Year, schedule.Month, day),
                        description.Name));
            })
            .OrderBy(e => e.Date)
            .ToList();

        EcoTelemetry.Tag(EcoTelemetry.Tags.ResultsCount, entries.Count);
        _logger.LogInformation("Returning {EntryCount} schedule entries for '{StreetName} {HouseNumber}'", entries.Count, request.StreetName, request.HouseNumber);

        return new QueryResult.Success(entries);
    }
}

internal class RequestValidator : AbstractValidator<Request>
{
    public RequestValidator()
    {
        RuleFor(x => x.TownName).NotEmpty();
        RuleFor(x => x.StreetName).NotEmpty();
        RuleFor(x => x.HouseNumber).NotEmpty();
    }
}
