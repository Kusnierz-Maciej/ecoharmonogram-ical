namespace EcoHarmonogram.Sandbox.Scenarios;

/// <summary>Central list of runnable scenarios, keyed by <see cref="IScenario.Name"/>.</summary>
public static class ScenarioRegistry
{
    public static readonly IReadOnlyList<IScenario> All =
    [
        new ProbeActionsScenario(),
        new ProbeApieScenario(),
        new EdgeCasesScenario(),
        new FindTestAddressesScenario(),
        new InvestigateAddressScenario(),
        new ProbeStreetListsScenario(),
    ];

    public static IScenario? Find(string name) =>
        All.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
}
