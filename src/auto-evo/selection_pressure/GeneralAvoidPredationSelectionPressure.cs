namespace AutoEvo;

using System;
using System.Collections.Generic;
using SharedBase.Archive;
using Mutant = CommonMutationFunctions.Mutant;

public class GeneralAvoidPredationSelectionPressure : SelectionPressure
{
    public const ushort SERIALIZATION_VERSION = 1;

    // Needed for translation extraction
    // ReSharper disable ArrangeObjectCreationWhenTypeEvident
    private static readonly LocalizedString NameString =
        new LocalizedString("MICHE_AVOID_PREDATION_SELECTION_PRESSURE");

    // ReSharper restore ArrangeObjectCreationWhenTypeEvident

    public GeneralAvoidPredationSelectionPressure(float weight) : base(weight, [
        AddOrganelleAnywhere.ThatCreateCompound(Compound.Oxytoxy),
        new AddOrganelleAnywhere(organelle => organelle.InternalName == CommonMutationFunctions.Nucleus.InternalName),
        new AddOrganelleAnywhere(organelle => organelle.HasPilusComponent,
            CommonMutationFunctions.Direction.Rear),
        new AddOrganelleAnywhere(organelle => organelle.HasMovementComponent,
            CommonMutationFunctions.Direction.Rear),
        new AddOrganelleAnywhere(organelle => organelle.HasSlimeJetComponent,
            CommonMutationFunctions.Direction.Rear),
        new AddOrganelleAnywhere(organelle => organelle.HasCiliaComponent),
        new MoveOrganelleBack(organelle => organelle.HasPilusComponent),
        new MoveOrganelleBack(organelle => organelle.HasSlimeJetComponent),
        new MoveOrganelleBack(organelle => organelle.HasMovementComponent),
        new UpgradeOrganelle(organelle => organelle.HasPilusComponent, Constants.PILUS_INJECTISOME_UPGRADE_NAME, true),
        new UpgradeOrganelle(organelle => organelle.HasSlimeJetComponent, SlimeJetComponent.MUCOCYST_UPGRADE_NAME,
            true),
        new UpgradeOrganelle(organelle => organelle.HasMovementComponent, new FlagellumUpgrades(0.5f)),
        new UpgradeOrganelle(organelle => organelle.HasMovementComponent, new FlagellumUpgrades(1.0f)),
        new ChangeMembraneType("double"),
        new ChangeMembraneType("cellulose"),
        new ChangeMembraneType("chitin"),
        new ChangeMembraneType("calciumCarbonate"),
        new ChangeMembraneType("silica"),
        new ChangeBacterialDimensions(),
        new ChangeColonySize(),
        new ChangeMembraneRigidity(true),
        new ChangeMembraneRigidity(false),
        new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Fear, 50.0f),
        new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Aggression, 50.0f),
        AddCellWithOrganelle.ThatCreateCompound(Compound.Oxytoxy),
        new AddCellWithOrganelle(organelle => organelle.HasPilusComponent,
            CommonMutationFunctions.Direction.Rear),
        new AddCellWithOrganelle(organelle => organelle.HasSlimeJetComponent,
            CommonMutationFunctions.Direction.Rear),
        new AddCellWithOrganelle(organelle => organelle.HasActomyosinComponent),
        new AddCellWithOrganelle(organelle => organelle.HasMovementComponent,
            CommonMutationFunctions.Direction.Rear),
    ])
    {
    }

    public override LocalizedString Name => NameString;

    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public override ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.GeneralAvoidPredationSelectionPressure;

    public static GeneralAvoidPredationSelectionPressure ReadFromArchive(ISArchiveReader reader, ushort version,
        int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var instance = new GeneralAvoidPredationSelectionPressure(reader.ReadFloat());

        instance.ReadBasePropertiesFromArchive(reader, 1);
        return instance;
    }

    public override float Score(Species species, Patch patch, SimulationCache cache)
    {
        if (species is not MicrobeSpecies and not MulticellularSpecies)
        {
            throw new ArgumentException(
                $"Species type {species.GetType().Name} is incompatible with cellular predation scoring",
                nameof(species));
        }

        var score = 1.0f;
        var colony = species as MicrobeSpecies;
        int count = colony?.ColonySize ?? 1;
        double avoided = 0;
        double abundance = 0;
        foreach (var predator in patch.SpeciesInPatch)
        {
            if (count > 1 && predator.Value > 0)
                abundance += predator.Value;

            // No Cannibalism
            // Compared by ID here to make sure temporary species variants are not allowed to predate themselves
            if (species.ID == predator.Key.ID)
            {
                continue;
            }

            // Predators come from the complete patch species collection, not filtered Miche occupants.
            if (predator.Key is not MicrobeSpecies and not MulticellularSpecies)
                continue;

            // Mutation pruning caches the aggregate avoidance score. Retaining every resident / variant
            // pair as well would grow the cache in proportion to the number of residents.
            var predationScore = cache.GetPredationScore(predator.Key, species, patch.Biome,
                cachePair: species.AutoEvoAttemptCache == 0, preyDensity: cache.GetSpeciesPopulation(patch, species));

            // Count the local feeding window that adhesion closes. Large hunters still eat the
            // entire group, and hunters too small to eat even a solitary cell exert no pressure.
            if (count > 1 && predator.Value > 0 && cache.ColonyPreventsFeeding(predator.Key, colony!))
                avoided += predator.Value;

            if (predationScore <= 1)
            {
                score += 3.0f - predationScore;
                continue;
            }

            score += 1 / predationScore;
        }

        // Keep the established relative score for ranking mutations. The population step
        // resolves actual attacks separately and only uses the physical foraging factor.
        float refuge = (float)(avoided / (abundance + 100));
        return score * (1 + 0.65f * refuge) * ForagingFactor(species, patch, cache);
    }

    public override float GetEnergy(Patch patch)
    {
        return 0;
    }

    internal static float ForagingFactor(Species species, Patch patch, SimulationCache cache)
    {
        if (species is not MicrobeSpecies { ColonySize: > 1 } colony)
            return 1;

        int count = colony.ColonySize;

        // A compact cluster has less exposed span in shifting flow, but interior cells compete
        // for resources. Large cells are expensive to coordinate even in still water.
        var water = patch.BiomeTemplate.WaterCurrents;
        float shear = Math.Clamp(water.Speed * water.InverseScale * MathF.Sqrt(water.Chaoticness), 0, 3);
        float span = colony.CompactColony ? MathF.Sqrt(count) : count - 1;
        float crowding = colony.CompactColony ? 0.02f * (count - 1) : 0;
        float size = cache.GetBaseHexSizeForSpecies(species) / Constants.BACTERIA_CELL_SCALE;
        float cost = crowding + 0.012f * (count - 1) * size + 0.005f * span * span * (1 + shear);
        return 1 / (1 + cost);
    }

    /// <summary>
    ///   Offer physical alternatives to adhesion without changing the metabolic layout.
    /// </summary>
    internal sealed class ChangeBacterialDimensions : IMutationStrategy<Species>
    {
        private static readonly BacterialForm[] Forms = Enum.GetValues<BacterialForm>();

        public bool Repeatable => false;

        public List<Mutant>? MutationsOf(Species baseSpecies, double mp, bool lawk, Random random,
            BiomeConditions biomeToConsider, SimulationCache cache)
        {
            if (baseSpecies is not MicrobeSpecies { IsBacteria: true, PlayerSpecies: false } microbe)
                return null;

            var shape = microbe.Morphology;
            var variants = new List<Mutant>();
            foreach (int step in new[] { -5, 5 })
            {
                Offer(shape with { GrowthChange = Math.Clamp(shape.GrowthChange + step, -15, 15) });
                Offer(shape with { TransportChange = Math.Clamp(shape.TransportChange + step, -15, 15) });
            }

            // Loss must remain possible on other branches, even when all local DOM is gone.
            if (shape.OrganicShare > 0)
                Offer(shape with { OrganicShare = Math.Max(0, shape.OrganicShare - 5) });

            if (shape.HydrolaseShare > 0)
                Offer(shape with { HydrolaseShare = Math.Max(0, shape.HydrolaseShare - 5) });

            Offer(shape with { VolumeChange = Math.Min(700, shape.VolumeChange + 50) });
            Offer(shape with { VolumeChange = Math.Max(-65, shape.VolumeChange - 25) });
            if (!microbe.CompactColony)
            {
                // This strategy runs once. A new form gets its reference dimensions this generation.
                foreach (var form in Forms)
                {
                    if (form == shape.Form || !shape.CanEvolveTo(form))
                        continue;

                    var next = shape.ChangeForm(form);
                    Offer(next);
                    if (form == BacterialForm.Rod)
                        Offer(next with { Elongation = -next.Elongation });
                }

                for (int step = -20; step <= 20; step += 40)
                {
                    if (shape.Form == BacterialForm.Rod)
                    {
                        Offer(shape with { Elongation = Math.Clamp(shape.Elongation + step, -100, 100) });
                        Offer(shape with { Taper = Math.Clamp(shape.Taper + step, 0, 100) });
                        Offer(shape with { Curvature = Math.Clamp(shape.Curvature + step, -100, 100) });
                    }
                    else if (shape.Form == BacterialForm.Pear)
                    {
                        Offer(shape with { PolarAsymmetry = Adjust(shape.PolarAsymmetry, step) });
                    }
                    else if (shape.IsPlate)
                    {
                        Offer(shape with { Flattening = Adjust(shape.Flattening, step) });
                        if (shape.HasCorners)
                            Offer(shape with { Angularity = Adjust(shape.Angularity, step) });
                    }
                }
            }

            return variants.Count > 0 ? variants : null;

            static int Adjust(int value, int step)
            {
                return Math.Clamp(value + step, MorphologySettings.MinimumShaping, 100);
            }

            void Offer(MorphologySettings candidate)
            {
                candidate = candidate.LimitHydrolases();
                double cost = shape.MutationCostTo(candidate);
                if (cost <= 0 || cost > mp)
                    return;

                var mutant = microbe.Clone(true);
                mutant.Morphology = candidate;
                variants.Add(new Mutant(mutant, mp - cost));
            }
        }
    }

    internal sealed class ChangeColonySize : IMutationStrategy<Species>
    {
        private const int AdhesionCost = 65;
        private const int ResizeCost = 5;

        public bool Repeatable => false;

        public List<Mutant>? MutationsOf(Species baseSpecies, double mp, bool lawk, Random random,
            BiomeConditions biomeToConsider, SimulationCache cache)
        {
            return Propose(baseSpecies, mp, null);
        }

        public List<Mutant>? Propose(Species baseSpecies, double mp, Patch? patch)
        {
            if (baseSpecies is not MicrobeSpecies { IsBacteria: true, PlayerSpecies: false } microbe)
                return null;

            int count = microbe.ColonySize;
            if (mp < (count == 1 ? AdhesionCost : ResizeCost))
                return null;

            var variants = new List<Mutant>();
            if (count == 1)
            {
                // Offer several founding sizes so a useful defence can cross a feeding threshold
                // even if the intermediate, shorter chain would have been selected against.
                Offer(3, false);
                Offer(5, false);
                Offer(8, false);
                Offer(4, true);
                Offer(7, true);
            }
            else
            {
                Offer(1, false);
                Offer(count - 1, microbe.CompactColony);
                Offer(count + 1, microbe.CompactColony);
                Offer(count + 3, microbe.CompactColony);
                Offer(count, !microbe.CompactColony);
            }

            // Also test the smallest group that closes each local engulfment window.
            // Equality still permits engulfment. Scoring checks the actual attack and digestion.
            if (patch != null)
            {
                float size = microbe.BaseHexSize;
                foreach (var (resident, population) in patch.SpeciesInPatch)
                {
                    if (population <= 0 || resident.ID == microbe.ID ||
                        resident is not MicrobeSpecies { CanEngulf: true } grazer)
                    {
                        continue;
                    }

                    float mouth = grazer.BaseHexSize;
                    if (mouth < size * count * Constants.ENGULF_SIZE_RATIO_REQ)
                        continue;

                    int needed = Math.Max(count + 1, 3);
                    while (needed <= FilamentPhysics.MaxLinks &&
                        mouth >= size * needed * Constants.ENGULF_SIZE_RATIO_REQ)
                    {
                        ++needed;
                    }

                    Offer(needed, false);
                    Offer(Math.Max(4, needed), true);
                }
            }

            return variants;

            void Offer(int size, bool compact)
            {
                if (size is < 1 or 2 or > FilamentPhysics.MaxLinks ||
                    (compact && (size is < 4 or > 7 || !microbe.Morphology.IsRound)))
                {
                    return;
                }

                int cost = Math.Max(1, Math.Abs(size - count)) * ResizeCost;
                if (count == 1)
                {
                    cost = AdhesionCost + (size - 3) * ResizeCost;
                }
                else if (size == 1)
                {
                    cost = ResizeCost;
                }

                if (cost > mp)
                    return;

                foreach (var variant in variants)
                {
                    var existing = (MicrobeSpecies)variant.Species;
                    if (existing.ColonySize == size && existing.CompactColony == compact)
                        return;
                }

                var mutant = microbe.Clone(true);
                mutant.ColonySize = size;
                mutant.CompactColony = compact;
                variants.Add(new Mutant(mutant, mp - cost));
            }
        }
    }
}
