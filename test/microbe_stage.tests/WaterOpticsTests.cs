using GdUnit4;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class WaterOpticsTests
{
    [TestCase]
    public void OpenWaterRespondsToNeighbouringIronAndLocalOxygen()
    {
        var ocean = CreatePatch("default", BiomeType.Epipelagic, 1);
        var deep = CreatePatch("mesopelagic", BiomeType.Mesopelagic, 2);
        float isolated = Background.CalculateMineralHaze(ocean);
        ocean.Adjacent.Add(deep);
        float early = Background.CalculateMineralHaze(ocean);
        AssertThat(early).IsGreater(isolated);
        AssertThat(early).IsLessEqual(1.0f);

        SetOxygen(ocean, 0.08f);
        float partial = Background.CalculateMineralHaze(ocean);
        AssertThat(partial).IsLess(early);
        AssertThat(partial).IsGreater(0.0f);

        SetOxygen(ocean, 0.21f);
        AssertThat(Background.CalculateMineralHaze(ocean)).IsEqual(0.0f);
        SetOxygen(ocean, 0);
        AssertThat(Background.CalculateMineralHaze(ocean)).IsEqual(early);
    }

    [TestCase]
    public void VentsAndFrozenOceansKeepTheirOwnPalette()
    {
        var vent = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
        AssertThat(Background.CalculateMineralHaze(vent)).IsEqual(0.0f);

        var ocean = CreatePatch("default", BiomeType.Epipelagic, 2);
        ocean.CurrentSnapshot.Background = "iceshelf";
        AssertThat(Background.CalculateMineralHaze(ocean)).IsEqual(0.0f);
    }

    private static Patch CreatePatch(string name, BiomeType type, int id)
    {
        var biome = SimulationParameters.Instance.GetBiome(name);
        return new Patch(new LocalizedString("Water test"), id, biome, type,
            new PatchSnapshot((BiomeConditions)biome.Conditions.Clone(), biome.Background), 1);
    }

    private static void SetOxygen(Patch patch, float amount)
    {
        var compounds = patch.Biome.ChangeableCompounds;
        var oxygen = compounds[Compound.Oxygen];
        oxygen.Ambient = amount;
        compounds[Compound.Oxygen] = oxygen;
    }
}
