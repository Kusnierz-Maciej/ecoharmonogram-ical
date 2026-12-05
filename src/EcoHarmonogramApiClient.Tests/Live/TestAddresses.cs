namespace EcoHarmonogramApiClient.Tests.Live;

/// <summary>An address that resolved cleanly when it was saved: one town, one street, a non-empty schedule.</summary>
internal sealed record TestAddress(string Town, string Street, string Number)
{
    public override string ToString() => $"{Town} / {Street} {Number}";
}

/// <summary>
/// Saved, dated test addresses across Poland (framework 09 §9.3: test data is found, not hard-coded). Live tests take
/// a random one, so the suite covers several municipalities over time instead of one fixed address.
/// </summary>
/// <remarks>
/// Found 2026-11-30 with <c>dotnet run --project src/EcoHarmonogram.Sandbox -- find-test-addresses 10</c> (towns with a
/// unique name, one per province, house number taken from the street's own list), plus the Tarnowskie Góry
/// town hall. When <c>Saved_test_addresses_still_resolve</c> fails, re-run the scenario and replace the entry that broke;
/// keep the list at 8+ entries.
/// </remarks>
internal static class TestAddresses
{
    public static readonly IReadOnlyList<TestAddress> All =
    [
        new("Tarnowskie Góry", "Rynek", "4"),              // Tarnowskie Góry, Śląskie: the town hall, a town with named streets
        new("Ruda Dolna", "Ruda Dolna", "1"),              // Aleksandrów Łódzki, Łódzkie: 5 types
        new("Odrowąż", "Żary", "1"),                       // Czarny Dunajec, Małopolskie: 6 types
        new("Momoty Górne", "Momoty Górne", "1"),          // Janów Lubelski, Lubelskie: 10 types
        new("Zbęchy-Pole", "Zbęchy-Pole", "1"),            // Krzywiń, Wielkopolskie: 9 types
        new("Przybyłów", "Przybyłów", "1"),                // Kłomnice, Śląskie: 7 types
        new("Frączki", "Frączki", "1"),                    // Dywity, Warmińsko-mazurskie: 5 types
        new("Łukawy", "Łukawy", "1"),                      // Żary, Lubuskie: 5 types
        new("Świdwie", "Świdwie", "1"),                    // Sępólno Krajeńskie, Kujawsko-pomorskie: 5 types
        new("Wierzbowo", "Wierzbowo", "1"),                // Mrągowo, Warmińsko-mazurskie: 3 types
        new("Zrecze Małe", "Zrecze Małe", "1"),            // Chmielnik, Świętokrzyskie: 8 types
    ];

    /// <summary>A random saved address; logged so a failure says which one.</summary>
    public static TestAddress Pick()
    {
        var address = All[Random.Shared.Next(All.Count)];
        Console.WriteLine($"test address: {address}");
        return address;
    }
}
