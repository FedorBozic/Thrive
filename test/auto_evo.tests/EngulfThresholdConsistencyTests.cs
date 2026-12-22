using System;
using System.Collections.Generic;
using Arch.Core;
using AutoEvo;
using Components;
using GdUnit4;
using static GdUnit4.Assertions;

/// <summary>
///   Tests that auto-evo engulf checks agree with gameplay at the exact size threshold.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class EngulfThresholdConsistencyTests
{
    private enum ThresholdSpeciesKind
    {
        Microbe,
        Multicellular,
    }

    /// <summary>
    ///   At the exact gameplay size threshold, engulfment gives a microbe a positive predation score.
    ///   Replacing its membrane with a cell wall removes that score at the same size.
    /// </summary>
    [TestCase]
    public void GetPredationScore_MicrobeAtExactThresholdCanPredate()
    {
        using var world = ThriveWorld.Create();
        var predator = CreateMicrobe(1, "ThresholdPredator", 3);
        var prey = CreateMicrobe(2, "ThresholdPrey", 2);
        var cache = CreateCache();
        var biome = SimulationParameters.Instance.GetBiome("aavolcanic_vent").Conditions;

        var predatorSize = cache.GetBaseHexSizeForSpecies(predator);
        var preySize = cache.GetBaseHexSizeForSpecies(prey);

        AssertThat(predatorSize).IsEqual(preySize * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(CheckGameplayEngulf(world, predator, predatorSize, preySize)).IsEqual(EngulfCheckResult.Ok);

        var coldScore = cache.GetPredationScore(predator, prey, biome);
        AssertThat(coldScore).IsGreater(0.0f);

        var warmScore = cache.GetPredationScore(predator, prey, biome);
        AssertThat(warmScore).IsEqual(coldScore);

        predator.MembraneType = SimulationParameters.Instance.GetMembrane("cellulose");
        predator.OnEdited();
        var walledCache = CreateCache();
        AssertThat(walledCache.GetBaseHexSizeForSpecies(predator)).IsEqual(preySize * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(predator.CanEngulf).IsFalse();
        AssertThat(walledCache.GetPredationScore(predator, prey, biome)).IsEqual(0.0f);
    }

    [TestCase]
    public void BacterialDimensionsCanMutateWithoutAddingOrganelles()
    {
        var original = CreateMicrobe(1, "Ancestor", 1);
        var cache = CreateCache();
        var biome = SimulationParameters.Instance.GetBiome("aavolcanic_vent").Conditions;
        var mutation = new GeneralAvoidPredationSelectionPressure.ChangeBacterialDimensions();
        var random = new Random(1);
        AssertThat(mutation.MutationsOf(original, 0, true, random, biome, cache)).IsNull();
        var variants = mutation.MutationsOf(original, 20, true, random, biome, cache)!;
        AssertThat(variants.Exists(v => ((MicrobeSpecies)v.Species).BaseHexSize > original.BaseHexSize)).IsTrue();
        AssertThat(variants.Exists(v => ((MicrobeSpecies)v.Species).BaseHexSize < original.BaseHexSize)).IsTrue();
        AssertThat(variants.Exists(v => !((MicrobeSpecies)v.Species).Morphology.IsRound)).IsTrue();
        foreach (var variant in variants)
        {
            var species = (MicrobeSpecies)variant.Species;
            AssertThat(species.Organelles.Count).IsEqual(1);
            AssertThat(variant.MP).IsEqual(20 - original.Morphology.MutationCostTo(species.Morphology));
        }

        AssertThat(original.Morphology == default).IsTrue();
    }

    [TestCase]
    public void BodyPlansRequireTheInheritedFormAndEnoughMutationPoints()
    {
        var original = CreateMicrobe(1, "Ancestor", 1);
        var cache = CreateCache();
        var biome = SimulationParameters.Instance.GetBiome("aavolcanic_vent").Conditions;
        var mutation = new GeneralAvoidPredationSelectionPressure.ChangeBacterialDimensions();
        var random = new Random(1);
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var shape = default(MorphologySettings).ChangeForm(form);
            original.Morphology = shape;
            var cheap = mutation.MutationsOf(original, MorphologySettings.FormCost - 1, true, random, biome, cache)!;
            AssertThat(cheap.Exists(v => ((MicrobeSpecies)v.Species).Morphology.Form != form)).IsFalse();
            var offered = mutation.MutationsOf(original, MorphologySettings.FormCost, true, random, biome, cache)!;
            foreach (var target in Enum.GetValues<BacterialForm>())
            {
                if (target == form)
                    continue;

                AssertThat(offered.Exists(v => ((MicrobeSpecies)v.Species).Morphology == shape.ChangeForm(target) &&
                    v.MP == 0)).IsEqual(shape.CanEvolveTo(target));
            }

            // Returning from a cube to its square ancestor also restores plate flattening.
            AssertThat(offered.Exists(v => ((MicrobeSpecies)v.Species).Morphology.Flattening > shape.Flattening))
                .IsEqual(form is BacterialForm.Coccus or BacterialForm.Cube || shape.IsPlate);
            bool moreAsymmetry = offered.Exists(v =>
                ((MicrobeSpecies)v.Species).Morphology.PolarAsymmetry > shape.PolarAsymmetry);
            AssertThat(moreAsymmetry).IsEqual(form is BacterialForm.Coccus or BacterialForm.Pear);
            AssertThat(offered.Exists(v => ((MicrobeSpecies)v.Species).Morphology.Angularity > shape.Angularity))
                .IsEqual(shape.IsPlate);
        }
    }

    [TestCase]
    public void AdhesionCostsMoreThanResizingAndOnlyPaysAgainstSuitableGrazers()
    {
        var prey = CreateMicrobe(1, "Solitary", 1);
        var grazer = CreateMicrobe(2, "Grazer", 3);
        var giant = CreateMicrobe(3, "Giant", 5);
        var settings = new WorldGenerationSettings
        {
            Seed = 1,
            WorldSize = WorldGenerationSettings.WorldSizeEnum.Small,
        };
        var patch = new GameWorld(settings, CreateMicrobe(100, "Player", 1)).Map.CurrentPatch!;
        patch.SpeciesInPatch.Clear();
        patch.AddSpecies(prey, 1000);
        var cache = CreateCache();
        var pressure = new GeneralAvoidPredationSelectionPressure(1);
        var strategy = new GeneralAvoidPredationSelectionPressure.ChangeColonySize();
        var random = new Random(1);
        AssertThat(strategy.MutationsOf(prey, 64, true, random, patch.Biome, cache)).IsNull();
        var first = strategy.MutationsOf(prey, 65, true, random, patch.Biome, cache)![0];
        var chain = (MicrobeSpecies)first.Species;
        chain.OnAttemptedInAutoEvo(true, false);
        AssertThat(first.MP).IsEqual(0.0);
        AssertThat(prey.ColonySize).IsEqual(1);
        AssertThat(chain.ColonySize).IsEqual(3);
        var resized = strategy.MutationsOf(chain, 5, true, random, patch.Biome, cache)!;
        AssertThat(resized.Exists(m => ((MicrobeSpecies)m.Species).ColonySize == 4 && m.MP == 0)).IsTrue();
        AssertThat(resized.Exists(m => ((MicrobeSpecies)m.Species).ColonySize == 1)).IsTrue();
        AssertThat(cache.GetSpeedForSpecies(chain)).IsLess(cache.GetSpeedForSpecies(prey));
        AssertThat(cache.GetEnergyBalanceForSpecies(chain, patch.Biome).Osmoregulation)
            .IsGreater(cache.GetEnergyBalanceForSpecies(prey, patch.Biome).Osmoregulation);
        AssertThat(pressure.Score(chain, patch, cache)).IsLess(pressure.Score(prey, patch, cache));

        patch.AddSpecies(grazer, 1000);
        AssertThat(cache.GetPredationScore(grazer, prey, patch.Biome)).IsGreater(0.0f);
        AssertThat(cache.GetPredationScore(grazer, chain, patch.Biome)).IsEqual(0.0f);
        AssertThat(pressure.Score(chain, patch, cache)).IsGreater(pressure.Score(prey, patch, cache));
        var longChain = chain.Clone(true);
        longChain.ColonySize = FilamentPhysics.MaxLinks;
        longChain.OnAttemptedInAutoEvo(true, false);
        AssertThat(pressure.Score(longChain, patch, cache)).IsLess(pressure.Score(chain, patch, cache));
        AssertThat(cache.GetPredationScore(giant, chain, patch.Biome)).IsGreater(0.0f);
        AssertThat(cache.ColonyPreventsFeeding(giant, chain)).IsFalse();
        AssertThat(cache.ColonyPreventsFeeding(grazer, chain)).IsTrue();

        var armoured = chain.Clone(true);
        armoured.MembraneType = SimulationParameters.Instance.GetMembrane("cellulose");
        armoured.OnAttemptedInAutoEvo(true, false);
        AssertThat(cache.ColonyPreventsFeeding(grazer, armoured)).IsFalse();
    }

    [TestCase]
    public void GetPredationScore_MulticellularAtExactThresholdCanPredate()
    {
        using var world = ThriveWorld.Create();
        var predator = CreateMulticellular(4, "ThresholdMulticellularPredator", 3);
        var prey = CreateMicrobe(5, "ThresholdPrey", 4);
        var cache = CreateCache();
        var biome = SimulationParameters.Instance.GetBiome("aavolcanic_vent").Conditions;

        var predatorCellSize = cache.GetBaseHexSizeForCellType(predator.CellTypes[0]);
        var preySize = cache.GetBaseHexSizeForSpecies(prey);

        AssertThat(predatorCellSize).IsEqual(3.0f);
        AssertThat(preySize).IsEqual(2.0f);
        AssertThat(predatorCellSize).IsEqual(preySize * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(CheckGameplayEngulf(world, predator, predatorCellSize, preySize)).IsEqual(EngulfCheckResult.Ok);

        var coldScore = cache.GetPredationScore(predator, prey, biome);
        AssertThat(coldScore).IsGreater(0.0f);

        var warmScore = cache.GetPredationScore(predator, prey, biome);
        AssertThat(warmScore).IsEqual(coldScore);
    }

    [TestCase]
    public void ChunkCompoundPressure_MicrobeThresholdMatrixIsInclusive()
    {
        AssertChunkCompoundPressureThresholdMatrix(ThresholdSpeciesKind.Microbe);
    }

    [TestCase]
    public void ChunkCompoundPressure_MulticellularThresholdMatrixIsInclusive()
    {
        AssertChunkCompoundPressureThresholdMatrix(ThresholdSpeciesKind.Multicellular);
    }

    [TestCase]
    public void ReproductionCompoundPressure_MicrobeThresholdMatrixIsInclusive()
    {
        AssertReproductionCompoundPressureThresholdMatrix(ThresholdSpeciesKind.Microbe);
    }

    [TestCase]
    public void ReproductionCompoundPressure_MulticellularThresholdMatrixIsInclusive()
    {
        AssertReproductionCompoundPressureThresholdMatrix(ThresholdSpeciesKind.Multicellular);
    }

    /// <summary>
    ///   Calls the gameplay check with unused engulfing capacity and an unattached, undigested target.
    /// </summary>
    private static EngulfCheckResult CheckGameplayEngulf(World world, Species species, float engulferSize,
        float targetSize)
    {
        var target = world.Create(new Engulfable(PhagocytosisPhase.None, Entity.Null)
        {
            BaseEngulfSize = targetSize,
        });
        var cellProperties = new CellProperties
        {
            MembraneType = species switch
            {
                MicrobeSpecies microbe => microbe.MembraneType,
                MulticellularSpecies multicellular => multicellular.CellTypes[0].MembraneType,
                _ => throw new ArgumentException("Unsupported test species", nameof(species)),
            },
        };
        var speciesMember = new SpeciesMember(species);
        var engulfer = new Engulfer
        {
            EngulfingSize = engulferSize,
            EngulfStorageSize = 100.0f,
        };

        return cellProperties.CanEngulfObject(ref speciesMember, ref engulfer, target);
    }

    private static SimulationCache CreateCache()
    {
        return new SimulationCache(new WorldGenerationSettings
        {
            Seed = 1,
        });
    }

    private static void AssertChunkCompoundPressureThresholdMatrix(ThresholdSpeciesKind speciesKind)
    {
        const float chunkSize = 2.0f;
        using var world = ThriveWorld.Create();

        var belowThreshold = CalculateChunkCompoundPressureScore(world, speciesKind, float.BitIncrement(chunkSize));
        var atThreshold = CalculateChunkCompoundPressureScore(world, speciesKind, chunkSize);
        var aboveThreshold = CalculateChunkCompoundPressureScore(world, speciesKind, float.BitDecrement(chunkSize));

        AssertThat(atThreshold).IsEqual(aboveThreshold);
        AssertThat(atThreshold).IsGreater(belowThreshold);
    }

    private static float CalculateChunkCompoundPressureScore(World world, ThresholdSpeciesKind speciesKind,
        float chunkSize)
    {
        var (species, patch, cache) = CreatePressureFixture(world, speciesKind, chunkSize);
        var pressure = new ChunkCompoundPressure("marineSnow", new LocalizedString("MARINE_SNOW"),
            Compound.Glucose, Compound.ATP, false, 1.0f);

        return pressure.Score(species, patch, cache);
    }

    private static void AssertReproductionCompoundPressureThresholdMatrix(ThresholdSpeciesKind speciesKind)
    {
        const float chunkSize = 2.0f;
        using var world = ThriveWorld.Create();

        var belowThreshold = CalculateReproductionCompoundPressureScore(world, speciesKind,
            float.BitIncrement(chunkSize));
        var atThreshold = CalculateReproductionCompoundPressureScore(world, speciesKind, chunkSize);
        var aboveThreshold = CalculateReproductionCompoundPressureScore(world, speciesKind,
            float.BitDecrement(chunkSize));

        AssertThat(atThreshold).IsEqual(aboveThreshold);
        AssertThat(atThreshold).IsGreater(belowThreshold);
    }

    private static float CalculateReproductionCompoundPressureScore(World world, ThresholdSpeciesKind speciesKind,
        float chunkSize)
    {
        var (species, patch, cache) = CreatePressureFixture(world, speciesKind, chunkSize);
        var pressure = new ReproductionCompoundPressure(Compound.Ammonia, false, 1.0f);

        return pressure.Score(species, patch, cache);
    }

    private static (Species Species, Patch Patch, SimulationCache Cache) CreatePressureFixture(World entityWorld,
        ThresholdSpeciesKind speciesKind, float chunkSize)
    {
        var worldSettings = new WorldGenerationSettings
        {
            Seed = 1,
            WorldSize = WorldGenerationSettings.WorldSizeEnum.Small,
        };

        var world = new GameWorld(worldSettings, CreateMicrobe(100, "PressurePlayer", 1));
        var patch = world.Map.CurrentPatch!;
        var chunk = SimulationParameters.Instance.GetBiome("mesopelagic").Conditions.Chunks["marineSnow"];
        chunk.Size = chunkSize;
        patch.Biome.Chunks = new Dictionary<string, ChunkConfiguration>
        {
            ["marineSnow"] = chunk,
        };

        Species species = speciesKind switch
        {
            ThresholdSpeciesKind.Microbe => CreateMicrobe(101, "PressureMicrobe", 6),
            ThresholdSpeciesKind.Multicellular => CreateMulticellular(102, "PressureMulticellular", 3),
            _ => throw new ArgumentOutOfRangeException(nameof(speciesKind), speciesKind, null),
        };

        var cache = new SimulationCache(worldSettings);
        var engulferSize = speciesKind switch
        {
            ThresholdSpeciesKind.Microbe => cache.GetBaseHexSizeForSpecies((MicrobeSpecies)species),
            ThresholdSpeciesKind.Multicellular =>
                cache.GetBaseHexSizeForCellType(((MulticellularSpecies)species).CellTypes[0]),
            _ => throw new ArgumentOutOfRangeException(nameof(speciesKind), speciesKind, null),
        };

        AssertThat(engulferSize).IsEqual(3.0f);
        AssertThat(chunk.Size).IsEqual(chunkSize);
        AssertThat(CheckGameplayEngulf(entityWorld, species, engulferSize, chunkSize))
            .IsEqual(chunkSize > 2.0f ? EngulfCheckResult.TargetTooBig : EngulfCheckResult.Ok);

        if (chunkSize > 2.0f)
            AssertThat(chunk.Size * Constants.ENGULF_SIZE_RATIO_REQ).IsGreater(engulferSize);

        return (species, patch, cache);
    }

    private static MicrobeSpecies CreateMicrobe(uint id, string epithet, int volume)
    {
        var simulationParameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(id, "Threshold", epithet)
        {
            IsBacteria = true,
            Morphology = new MorphologySettings(0, 0, 0, (volume - 1) * 100),
            MembraneType = simulationParameters.GetMembrane("single"),
        };

        species.Organelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("cytoplasm"),
            new Hex(0, 0), 0));

        species.OnEdited();
        return species;
    }

    private static MulticellularSpecies CreateMulticellular(uint id, string epithet, int cytoplasmCount)
    {
        var simulationParameters = SimulationParameters.Instance;
        var cellType = new CellType(simulationParameters.GetMembrane("single"))
        {
            CellTypeName = "ThresholdCell",
        };

        for (var i = 0; i < cytoplasmCount; ++i)
        {
            cellType.ModifiableOrganelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("cytoplasm"),
                new Hex(i * 4, 0), 0));
        }

        var species = new MulticellularSpecies(id, "Threshold", epithet);
        species.ModifiableCellTypes.Add(cellType);
        species.ModifiableGameplayCells.AddFast(new CellTemplate(cellType, new Hex(0, 0), 0),
            new List<Hex>(), new List<Hex>());
        species.OnEdited();
        return species;
    }
}
