using System.Linq;
using GdUnit4;
using static GdUnit4.Assertions;

/// <summary>
///   Tests for <see cref="AmmoniaProductionEffect"/>
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class AmmoniaProductionEffectTests
{
    /// <summary>
    ///   When the world has no ammonia, the patches have no ammonia clouds. Ammonia produced by species must then
    ///   get a positive cloud size so that density and amount describe the same supply.
    /// </summary>
    [TestCase]
    public void ProducedAmmonia_GetsCloudAmountInPatchWithoutAmmonia()
    {
        var settings = new WorldGenerationSettings
        {
            Seed = 1,
            WorldSize = WorldGenerationSettings.WorldSizeEnum.Small,
            AmmoniaLevel = WorldGenerationSettings.CompoundLevel.None,
        };

        var world = new GameWorld(settings);

        var patch = world.Map.Patches.Values.First(p =>
            p.Biome.ChangeableCompounds.TryGetValue(Compound.Ammonia, out var ammoniaData) &&
            ammoniaData.Amount <= 0 &&
            p.Biome.ChangeableCompounds.TryGetValue(Compound.Nitrogen, out var nitrogen) && nitrogen.Ambient > 0);

        // The cloud test needs a net producer after the cell's growth requirement is deducted.
        patch.Biome.ModifyLongTermCondition(Compound.Nitrogen, new BiomeCompoundProperties { Ambient = 1 });

        var species = CreateNitrogenFixer();

        patch.SpeciesInPatch.Clear();
        patch.AddSpecies(species, 100000);

        new AmmoniaProductionEffect(world).OnTimePassed(1, 1);

        var ammonia = patch.Biome.ChangeableCompounds[Compound.Ammonia];
        AssertThat(float.IsFinite(ammonia.Density)).IsTrue();
        AssertThat(ammonia.Density).IsGreater(0.0f);
        AssertThat(ammonia.Amount).IsEqual(Constants.AMMONIA_PRODUCTION_DEFAULT_CLOUD_AMOUNT);
    }

    private static MicrobeSpecies CreateNitrogenFixer()
    {
        var parameters = SimulationParameters.Instance;

        var species = new MicrobeSpecies(1001, "Ammonia", "producer")
        {
            IsBacteria = true,
            MembraneType = parameters.GetMembrane("single"),
        };

        var fixer = parameters.GetOrganelleType("nitrogenase");
        species.Organelles.Add(new OrganelleTemplate(fixer, new Hex(0, 0), 0));

        species.OnEdited();
        return species;
    }
}
