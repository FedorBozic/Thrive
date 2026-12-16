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
        float isolated = Background.CalculateWaterHaze(ocean).Minerals;
        ocean.Adjacent.Add(deep);
        float early = Background.CalculateWaterHaze(ocean).Minerals;
        AssertThat(early).IsGreater(isolated);
        AssertThat(early).IsLessEqual(1.0f);

        SetOxygen(ocean, 0.08f);
        float partial = Background.CalculateWaterHaze(ocean).Minerals;
        AssertThat(partial).IsLess(early);
        AssertThat(partial).IsGreater(0.0f);

        SetOxygen(ocean, 0.21f);
        AssertThat(Background.CalculateWaterHaze(ocean).Minerals).IsEqual(0.0f);
        SetOxygen(ocean, 0);
        AssertThat(Background.CalculateWaterHaze(ocean).Minerals).IsEqual(early);
    }

    [TestCase]
    public void PrecipitationNeedsIronAndSettlesEvenWhenOxygenStaysHigh()
    {
        var ocean = CreatePatch("default", BiomeType.Epipelagic, 1);
        ocean.RecordSnapshot(false);
        SetOxygen(ocean, 0.21f);
        AssertThat(Background.CalculateWaterHaze(ocean).Rust).IsEqual(0.0f);

        ocean.Adjacent.Add(CreatePatch("mesopelagic", BiomeType.Mesopelagic, 2));
        float peak = Background.CalculateWaterHaze(ocean).Rust;
        AssertThat(peak).IsGreater(0.9f);
        ocean.RecordSnapshot(false);
        AssertThat(Background.CalculateWaterHaze(ocean).Rust).IsEqual(peak);

        float previous = peak;
        for (int i = 0; i < Constants.PATCH_HISTORY_RANGE; ++i)
        {
            ocean.RecordSnapshot(false);
            float current = Background.CalculateWaterHaze(ocean).Rust;
            AssertThat(current).IsLessEqual(previous);
            if (i == 2)
            {
                AssertThat(current).IsGreater(0.0f);
                AssertThat(current).IsLess(peak);
            }

            previous = current;
        }

        AssertThat(previous).IsEqual(0.0f);
        SetOxygen(ocean, 0);
        AssertThat(Background.CalculateWaterHaze(ocean).Rust).IsEqual(0.0f);
    }

    [TestCase]
    public void SmallOxygenIncreasesAccumulateInIronBearingWater()
    {
        var deep = CreatePatch("mesopelagic", BiomeType.Mesopelagic, 1);
        SetOxygen(deep, 0.04f);
        AssertThat(Background.CalculateWaterHaze(deep).Rust).IsEqual(0.0f);
        deep.RecordSnapshot(false);
        SetOxygen(deep, 0.05f);
        float first = Background.CalculateWaterHaze(deep).Rust;
        AssertThat(first).IsGreater(0.0f);
        deep.RecordSnapshot(false);
        SetOxygen(deep, 0.06f);
        AssertThat(Background.CalculateWaterHaze(deep).Rust).IsGreater(first);
    }

    [TestCase]
    public void VentsAndFrozenOceansKeepTheirOwnPalette()
    {
        var vent = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
        AssertThat(Background.CalculateWaterHaze(vent).Minerals).IsEqual(0.0f);

        var ocean = CreatePatch("default", BiomeType.Epipelagic, 2);
        ocean.CurrentSnapshot.Background = "iceshelf";
        AssertThat(Background.CalculateWaterHaze(ocean).Minerals).IsEqual(0.0f);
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
