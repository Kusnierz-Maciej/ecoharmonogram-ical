using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Security;

public class SecuritySettings
{
    public const int DefaultClientIdLength = 8;

    /// <summary>Allowed <c>apiKey</c> values (GUIDs). Empty = no authentication.</summary>
    public List<Guid> ApiKeys { get; init; } = [];

    /// <summary>
    /// Length of the client id written to logs and spans instead of the raw <c>apiKey</c>: the first N hex
    /// characters of the key's SHA-256 hash. Default 8, the length logged since v1.1.1, so older log lines still
    /// match; longer ids only extend the old ones.
    /// </summary>
    public int ClientIdLength { get; init; } = DefaultClientIdLength;
}

public sealed class SecuritySettingsValidator : IValidateOptions<SecuritySettings>
{
    public const int MinClientIdLength = 4;
    public const int MaxClientIdLength = 64; // SHA-256 as hex

    public ValidateOptionsResult Validate(string? name, SecuritySettings options) =>
        options.ClientIdLength is < MinClientIdLength or > MaxClientIdLength
            ? ValidateOptionsResult.Fail(
                $"Security:ClientIdLength must be between {MinClientIdLength} and {MaxClientIdLength} (got {options.ClientIdLength}).")
            : ValidateOptionsResult.Success;
}
