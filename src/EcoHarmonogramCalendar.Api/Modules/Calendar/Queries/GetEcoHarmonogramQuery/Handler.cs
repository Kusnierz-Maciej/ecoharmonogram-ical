using EcoHarmonogramApiClient;
using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;
using EcoHarmonogramCalendar.Api.Modules.Calendar.Resolution;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;

/// <summary>
/// The calendar query: validates the request, resolves the address with the shared <see cref="AddressResolver"/>
/// (the same rules as the URL builder's lookups) and leaves out the excluded waste types.
/// </summary>
internal class Handler
{
    /// <inheritdoc cref="AddressResolver.MaxStreetsToCompare"/>
    internal const int MaxStreetsToCompare = AddressResolver.MaxStreetsToCompare;

    /// <inheritdoc cref="AddressResolver.StreetNameNotFound"/>
    internal const int StreetNameNotFound = AddressResolver.StreetNameNotFound;

    private readonly ILogger<Handler> _logger;
    private readonly IValidator<Request> _validator;
    private readonly AddressResolver _resolver;

    public Handler(ILogger<Handler> logger, IValidator<Request> validator, IEcoHarmonogramApi api, TimeProvider? time = null)
    {
        _logger = logger;
        _validator = validator;
        _resolver = new AddressResolver(logger, api, time ?? TimeProvider.System);
    }

    public async Task<QueryResult> Handle(Request request, CancellationToken cancellationToken = default)
    {
        var validationResult = await _validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.ValidationFailed, "Missing required parameters.");
            return new QueryResult.ValidationFailed(validationResult.ToDictionary());
        }

        var resolved = await _resolver.ResolveAsync(
            new AddressQuery(request.TownName!, request.District, request.StreetName!, request.HouseNumber!, request.Side),
            cancellationToken);
        if (resolved.Failure is { } failure)
            return failure;

        // exclude= names whole waste types, compared as NameKeys: "termin platnosci", "TERMIN_PŁATNOŚCI" and
        // "termin_platnosci" are the same; a name containing a comma is written with "_" in its place.
        var excludedKeys = (request.Exclude ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NameKey.Of)
            .Where(k => k.Length > 0)
            .ToHashSet();

        var entries = resolved.Entries!
            .Where(e => !excludedKeys.Contains(NameKey.Of(e.Title)))
            .ToList();

        EcoTelemetry.Tag(EcoTelemetry.Tags.ResultsCount, entries.Count);
        _logger.LogInformation("Returning {EntryCount} schedule entries for '{StreetName} {HouseNumber}'", entries.Count, request.StreetName, request.HouseNumber);

        return new QueryResult.Success(entries, resolved.Town!.Name, resolved.StreetName!);
    }
}

internal class RequestValidator : AbstractValidator<Request>
{
    public RequestValidator(IOptions<CalendarSettings> settings)
    {
        RuleFor(x => x.TownName).NotEmpty();
        RuleFor(x => x.StreetName).NotEmpty();
        RuleFor(x => x.HouseNumber).NotEmpty();
        RuleFor(x => x.Name)
            .MaximumLength(settings.Value.MaxNameLength)
            .Must(name => name is null || !name.Any(char.IsControl))
            .WithMessage("'Name' must not contain control characters (such as line breaks).");
    }
}
