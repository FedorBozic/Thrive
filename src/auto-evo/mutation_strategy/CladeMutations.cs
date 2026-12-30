namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;
using static CommonMutationFunctions;
using Operation = MutationPlan.Operation;

/// <summary>
///   Execute one JSON proposal against a clone. Only complete designs leave the search. Intermediate
///   forms can run at an ATP deficit while a complementary change is still affordable.
/// </summary>
internal sealed class CladeMutations
{
    private readonly Patch patch;
    private readonly SimulationCache cache;
    private readonly Random random;
    private readonly AutoEvoGlobalCache global;
    private readonly WorldGenerationSettings settings;
    private readonly Dictionary<OrganelleDefinition, (MicrobeSpecies Cell, uint VisualOrigin)> donors;
    private readonly List<Hex> positions = new();
    private readonly List<Hex> temporary = new();
    private readonly HashSet<Hex> occupied = new();
    private readonly Dictionary<OrganelleDefinition, int> specialization = new();
    private readonly List<(uint Id, double Rank)> ranks = new();
    private readonly HashSet<uint> sampled = new();
    private readonly long seed;
    private readonly bool exhaustive;

    public CladeMutations(Patch patch, SimulationCache cache, AutoEvoGlobalCache global, Random random,
        long seed, bool exhaustive)
    {
        this.patch = patch;
        this.cache = cache;
        this.global = global;
        this.random = random;
        this.seed = seed;
        this.exhaustive = exhaustive;
        settings = cache.WorldSettings;
        donors = settings.Difficulty.OrganelleUnlocksEnabled ? patch.GetGeneDonors() : new();
    }

    // The replay and the extra proposal must remove exactly the same system and preserve transport.
    public static MicrobeSpecies? WithoutInjector(MicrobeSpecies carrier)
    {
        if (!carrier.IsBacteria || carrier.PlayerSpecies)
            return null;

        var weapon = carrier.Organelles.SingleOrDefault(o => o.Definition.PenetrationSlider != null);
        if (weapon == null || !BacterialSystemLayout.CanRemove(carrier.Organelles, weapon))
            return null;

        var copy = WithoutSystem(carrier, weapon.Definition);
        copy.OnEdited();
        return copy;
    }

    // A preselected legal loss always removes the system. The ordinary RemoveSystem
    // operation may instead sample a single expression decrement.
    public static MicrobeSpecies WithoutSystem(MicrobeSpecies parent, OrganelleDefinition system)
    {
        var copy = parent.Clone(true);
        copy.Organelles.Remove(copy.Organelles.Single(o => o.Definition == system));
        copy.OnAttemptedInAutoEvo(true, false);
        return copy;
    }

    public Mutant? TryPlan(MicrobeSpecies parent, MutationPlan plan, double mp, int? sliderStart = null)
    {
        // A player can donate a founding cohort. The hypothetical descendant is an AI cell,
        // and CladePopulation never applies a mutation to the player in place.
        var current = parent;
        if (parent.PlayerSpecies)
        {
            current = parent.Clone(true);
            current.OnAttemptedInAutoEvo(true, false, specialization);
        }

        if (plan.Type != Operation.Sequence)
            return Apply(current, plan, mp, parent.PlayerSpecies, sliderStart);

        foreach (var step in plan.Steps)
        {
            var result = Apply(current, step, mp, parent.PlayerSpecies);
            if (result == null)
            {
                if (step.Optional)
                    continue;

                return null;
            }

            current = (MicrobeSpecies)result.Value.Species;
            mp = result.Value.MP;
        }

        return new Mutant(current, mp);
    }

    // One search slot can try several routes to solvency. A partial improvement may fund
    // the next step, but must not reach the shortlist until the actual clade budget is viable.
    public Mutant? RestoreEnergy(CladeBudget resident, CladeCommunity site, CladeRules rules, double mp,
        PopulationAccounting.MutationProfile? profile)
    {
        if (resident.NetATP >= 0 || resident.Design is not MicrobeSpecies parent)
            return null;

        if (profile != null)
            ++profile.RepairAttempts;

        var current = parent;
        if (parent.PlayerSpecies)
        {
            current = parent.Clone(true);
            current.OnAttemptedInAutoEvo(true, false, specialization);
        }

        double balance = resident.NetATP;
        for (int round = 0; round < rules.Strategies.ATPRepairRounds; ++round)
        {
            Mutant? best = null;
            foreach (var action in rules.Strategies.ATPRepairs)
            {
                // A generic slider action in a repair goal compares all expressed systems,
                // including proteins that consume ATP. Reducing upkeep can beat more production.
                if (action.System == null && action.Type is Operation.IncreaseExpression
                    or Operation.DecreaseExpression or Operation.ImproveEfficiency)
                {
                    for (int i = 0; i < current.Organelles.Count; ++i)
                    {
                        var kind = action.Type == Operation.ImproveEfficiency ?
                            OrganelleSlider.Kind.Yield : OrganelleSlider.Kind.Expression;
                        int levels = action.Type == Operation.DecreaseExpression ? -1 : 1;
                        foreach (var slider in current.Organelles[i].Definition.Sliders.Values)
                        {
                            if (slider.Effect == kind &&
                                TryAdjustSlider(current, i, slider, levels, mp, out var variant))
                            {
                                variant.Species.OnAttemptedInAutoEvo(true, false);
                                Consider(variant);
                            }
                        }
                    }
                }
                else if (action.Type == Operation.AdjustPermeability)
                {
                    // Either neighbour can save ATP in the current water. Let the same local budget
                    // decide which one to keep, independently of the order of exploration draws.
                    var options = new MetabolicStabilityPressure.AdjustPermeability().MutationsOf(current, mp,
                        settings.LAWK, random, patch.Biome, cache);
                    if (options == null)
                        continue;

                    foreach (var candidate in options)
                    {
                        ((MicrobeSpecies)candidate.Species).OnAttemptedInAutoEvo(true, false, specialization);
                        Consider(candidate);
                    }
                }
                else if (Apply(current, action, mp, parent.PlayerSpecies) is { } option)
                {
                    Consider(option);
                }
            }

            if (best == null)
                break;

            if (balance > 0)
            {
                if (profile != null)
                    ++profile.Repairs;

                return best;
            }

            current = (MicrobeSpecies)best.Value.Species;
            mp = best.Value.MP;

            void Consider(Mutant candidate)
            {
                if (profile != null)
                    ++profile.RepairEvaluations;

                var trial = new CladeBudget(candidate.Species, candidate.Species, patch, cache, rules, site.Resources);
                if (trial.NetATP <= balance || (trial.NetATP >= 0 && trial.Fitness <= 0))
                    return;

                balance = trial.NetATP;
                best = candidate;
            }
        }

        return null;
    }

    private static Mutant? ChangeForaging(MicrobeSpecies cell, MutationPlan plan, double mp)
    {
        if (!cell.IsBacteria)
            return null;

        var strategy = plan.Strategy ?? cell.Foraging;
        var shape = cell.Morphology with
        {
            AmmoniaCapture = cell.Morphology.AmmoniaCapture + plan.AmmoniaCaptureStep,
            PhosphateCapture = cell.Morphology.PhosphateCapture + plan.PhosphateCaptureStep,
        };

        if (shape.AmmoniaCapture is < 0 or > NutrientUptake.MaximumCapture ||
            shape.PhosphateCapture is < 0 or > NutrientUptake.MaximumCapture)
        {
            return null;
        }

        // Propose the minimum activity needed for the requested swimming behaviour in the same
        // step. Tuning transport alone must leave a dormant inherited strategy dormant.
        float activity = cell.Behaviour.Activity;
        if (plan.Strategy is ForagingStrategy.FollowSignal or ForagingStrategy.Depletion or ForagingStrategy.Hybrid)
            activity = Math.Max(activity, Constants.SESSILE_ACTIVITY_THRESHOLD);

        // Behaviour changes are free, like activity. Hardware must already be present
        // or acquired by a legal earlier step in this proposal.
        double cost = cell.Morphology.MutationCostTo(shape);
        if (cost > mp || (strategy == cell.Foraging && shape == cell.Morphology && activity == cell.Behaviour.Activity))
            return null;

        var child = cell.Clone(true);
        child.ModifiableBehaviour.Activity = activity;
        if (plan.Strategy != null && ForagingRules.Effective(child, strategy) != strategy)
            return null;

        child.Foraging = strategy;
        child.Morphology = shape;
        return new Mutant(child, mp - cost);
    }

    private Mutant? Apply(MicrobeSpecies cell, MutationPlan plan, double mp, bool player, int? sliderStart = null)
    {
        Mutant? result = plan.Type switch
        {
            Operation.AcquireSystem => Acquire(cell, plan.System, mp, false, player),
            Operation.HorizontalTransfer => Acquire(cell, null, mp, true, player),
            Operation.IncreaseExpression =>
                Adjust(cell, plan.System, OrganelleSlider.Kind.Expression, 1, mp, sliderStart),
            Operation.DecreaseExpression =>
                Adjust(cell, plan.System, OrganelleSlider.Kind.Expression, -1, mp, sliderStart),
            Operation.ImproveEfficiency => Adjust(cell, plan.System, OrganelleSlider.Kind.Yield, 1, mp, sliderStart),
            Operation.RepairATPDeficit => Pick(new RepairAtpDeficit()),
            Operation.AdjustTolerance => Pick(new ModifyEnvironmentalTolerance()),

            // One general activity proposal per draw. At either limit only an inward change is useful.
            Operation.AdjustActivity => Pick(new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Activity,
                cell.Behaviour.Activity >= Constants.MAX_SPECIES_ACTIVITY ? 0 : 150,
                cell.Behaviour.Activity <= 0 ? 0 : -150)),

            Operation.ReduceActivity => cell.Behaviour.Activity <= 0 ? null :
                Pick(new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Activity, -150)),
            Operation.IncreaseAggression => cell.Behaviour.Aggression >= Constants.MAX_SPECIES_AGGRESSION ? null :
                Pick(new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Aggression, 100)),
            Operation.IncreaseOrganicTransport => global.DisableOrganicUptake ? null :
                Pick(new DissolvedOrganicPressure.IncreaseTransport()),
            Operation.IncreaseHydrolases => global.DisableOrganicUptake || global.DisableHydrolysis ? null :
                Pick(new ParticulateOrganicPressure.IncreaseHydrolases()),
            Operation.ChangeMorphology =>
                Pick(new GeneralAvoidPredationSelectionPressure.ChangeBacterialDimensions(allowCapture: true)),
            Operation.ChangeMembrane => Pick(new ChangeMembraneType(SimulationParameters.Instance.GetAllMembranes()
                .Where(m => m != cell.MembraneType).ToList().Random(random).InternalName)),
            Operation.AdjustPermeability => Pick(new MetabolicStabilityPressure.AdjustPermeability()),
            Operation.AdjustPhPreference => Pick(new MetabolicStabilityPressure.AdjustPhPreference()),
            Operation.ChangeColonySize => Sample(
                new GeneralAvoidPredationSelectionPressure.ChangeColonySize().Propose(cell, mp, patch)),
            Operation.GrowForPrey => GrowForPrey(cell, mp),
            Operation.ImproveMovement => Pick(new UpgradeOrganelle(o => o.HasMovementComponent,
                new FlagellumUpgrades(1.0f))),
            Operation.AdjustPili => AdjustPili(cell, mp, player),
            Operation.AdjustInjector => AdjustInjector(cell, mp),
            Operation.ChangeForaging => ChangeForaging(cell, plan, mp),
            Operation.TuneReceptor => cell.IsBacteria &&
                Chemoreception.Target(cell.Organelles.Organelles) is Compound.Phosphates or Compound.Ammonia ?
                Pick(new UpgradeOrganelle(o => o.InternalName == "chemoreceptor", plan.ReceptorUpgrade!, true)) :
                null,
            Operation.AdjustWallThickness => AdjustWallThickness(cell, mp),
            Operation.RemoveSystem => Pick(new RemoveOrganelle(o => o != Nucleus && o.InternalName != "cytoplasm")),
            _ => throw new ArgumentOutOfRangeException(nameof(plan)),
        };

        if (result is not { Species: MicrobeSpecies candidate } proposal || proposal.MP < 0)
            return null;

        candidate.OnAttemptedInAutoEvo(true, false, specialization);
        return proposal;

        Mutant? Pick(IMutationStrategy<Species> strategy)
        {
            return Sample(strategy.MutationsOf(cell, mp, settings.LAWK, random, patch.Biome, cache));
        }

        Mutant? Sample(List<Mutant>? choices)
        {
            return choices is { Count: > 0 } ? choices[random.Next(choices.Count)] : null;
        }
    }

    private Mutant? AdjustInjector(MicrobeSpecies cell, double mp)
    {
        // Acquisition has its own MP cost. An inherited injector can change one paid
        // setting at a time, leaving its layout and other upgrades intact.
        var definition = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        int index = FindSystem(cell, definition);
        if (index < 0 || !cell.IsBacteria)
            return null;

        var slider = random.Next(3) switch
        {
            0 => definition.PenetrationSlider,
            1 => definition.PayloadStrengthSlider,
            _ => definition.ReassemblySpeedSlider,
        };

        int step = random.Next(2) == 0 ? 1 : -1;
        if (TryAdjustSlider(cell, index, slider, step, mp, out var variant) ||
            TryAdjustSlider(cell, index, slider, -step, mp, out variant))
        {
            return variant;
        }

        return null;
    }

    private Mutant? AdjustWallThickness(MicrobeSpecies cell, double mp)
    {
        // Acquisition and loss are separate system mutations. Try the other direction at a limit.
        for (int i = 0; i < cell.Organelles.Count; ++i)
        {
            if (cell.Organelles[i].Definition.WallThicknessSlider is not { } slider)
                continue;

            int step = random.Next(2) == 0 ? 1 : -1;
            if (TryAdjustSlider(cell, i, slider, step, mp, out var variant) ||
                TryAdjustSlider(cell, i, slider, -step, mp, out variant))
            {
                return variant;
            }
        }

        return null;
    }

    private Mutant? AdjustPili(MicrobeSpecies cell, double mp, bool player)
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("pilus");
        bool ground = PilusAttachment.HasGround(patch.BiomeType);
        int index = FindSystem(cell, definition);
        if (index < 0)
        {
            // A new system needs its first adhesive level to provide any benefit.
            if (!ground || Acquire(cell, definition.InternalName, mp, false, player) is not { } addition)
                return null;

            cell = (MicrobeSpecies)addition.Species;
            index = FindSystem(cell, definition);
            mp = addition.MP;
        }

        var strength = PilusStrength.From(definition, cell.Organelles[index].Upgrades);
        if (ground && strength.Adhesion == 0)
            return Adjust(cell, definition.InternalName, OrganelleSlider.Kind.Adhesion, 1, mp);

        // Try a single affordable step. Open water can select for shedding unused equipment.
        int start = random.Next(4);
        for (int i = 0; i < 4; ++i)
        {
            int option = (start + i) % 4;
            int change = option < 2 ? -1 : 1;
            if (!ground && change > 0)
                continue;

            var key = option % 2 == 0 ? PilusStrength.AdhesionId : PilusStrength.LocomotionId;
            if (TryAdjustSlider(cell, index, definition.Sliders[key], change, mp, out var candidate))
                return candidate;
        }

        return null;
    }

    private Mutant? Adjust(MicrobeSpecies cell, string? system, OrganelleSlider.Kind kind, int levels, double mp,
        int? sliderStart = null)
    {
        int count = cell.Organelles.Count;
        int start = sliderStart ?? random.Next(count);
        for (int i = 0; i < count; ++i)
        {
            int index = (start + i) % count;
            var definition = cell.Organelles[index].Definition;
            if (system != null && definition.InternalName != system)
                continue;

            foreach (var slider in definition.Sliders.Values)
            {
                if (slider.Effect == kind && TryAdjustSlider(cell, index, slider, levels, mp, out var mutant))
                    return mutant;
            }
        }

        return null;
    }

    private Mutant? Acquire(MicrobeSpecies cell, string? name, double mp, bool transfer, bool player)
    {
        var parameters = SimulationParameters.Instance;
        if (name != null)
            return TryAdd(parameters.GetOrganelleType(name));

        // Keep the injector's probability in the original pool, including horizontal transfer.
        // Granules share only non-injector outcomes. A named acquisition still has exactly one target.
        OrganelleDefinition? chosen = null;
        OrganelleDefinition? granules = null;
        int count = 0;
        int alternatives = 0;
        foreach (var system in transfer ? donors.Keys : parameters.GetAllOrganelles())
        {
            if (!CanAdd(system))
                continue;

            if (system.GlycogenCapacity > 0)
            {
                granules = system;
                continue;
            }

            if (system.PenetrationSlider == null)
                ++alternatives;

            if (random.Next(++count) == 0)
                chosen = system;
        }

        if (granules != null && chosen?.PenetrationSlider == null &&
            (chosen == null || random.Next(alternatives + 1) == 0))
        {
            chosen = granules;
        }

        return chosen == null ? null : TryAdd(chosen);

        bool CanAdd(OrganelleDefinition system)
        {
            if (system.MPCost > mp || system.DisabledForGameplay || system.Unimplemented ||
                (settings.LAWK && !system.LAWK) || (system.RequiresNucleus && cell.IsBacteria) ||
                (global.DisableThermosynthesis && system.InternalName == "thermosynthase") ||
                (global.DisableCarbohydrateReserves && system.GlycogenCapacity > 0) ||
                system.IsIncompatibleWithMembrane(cell.MembraneType) ||
                (!CanPlaceInMicrobeStage(system) && !(cell.IsBacteria && system.AutoEvoCanDevelop)))
            {
                return false;
            }

            bool present = FindSystem(cell, system) >= 0;
            if (present)
                return !cell.IsBacteria && !system.Unique && !transfer;

            if (!transfer && (!settings.Difficulty.OrganelleUnlocksEnabled || system.AvailableFromStart))
                return system.MeetsPatchRequirements(patch.Biome);

            // An undiscovered system cannot arise independently through a niche recipe.
            return !player && cell.IsBacteria && donors.TryGetValue(system, out var donor) &&
                donor.Cell.ID != cell.ID;
        }

        Mutant? TryAdd(OrganelleDefinition system)
        {
            if (!CanAdd(system))
                return null;

            var child = cell.Clone(true);
            if (!AddOrganelle(system, Direction.Neutral, child, positions, temporary, occupied, random))
                return null;

            if (cell.IsBacteria && donors.TryGetValue(system, out var donor))
                child.Organelles[FindSystem(child, system)].VisualOrigin = donor.VisualOrigin;

            return new Mutant(child, mp - system.MPCost);
        }
    }

    private Mutant? GrowForPrey(MicrobeSpecies cell, double mp)
    {
        if (!cell.IsBacteria)
            return null;

        if (!exhaustive)
            ModifyExistingSpecies.SamplePrey(patch, cell.ID, seed, ranks, sampled);

        double best = 0;
        var shape = cell.Morphology;
        foreach (var (resident, density) in patch.SpeciesInPatch)
        {
            if (resident.ID == cell.ID || resident is not MicrobeSpecies prey || density <= 0 ||
                (sampled.Count > 0 && !sampled.Contains(prey.ID)))
            {
                continue;
            }

            int volume = ModifyExistingSpecies.HuntingVolume(cell, prey);
            if (volume <= cell.Morphology.VolumeChange + 100)
                continue;

            var candidate = cell.Morphology with { VolumeChange = volume - 100 };
            double value = PredationEffectivenessPressure.PreyEnergy(prey, density) / candidate.RelativeVolume;
            if (value > best && cell.Morphology.MutationCostTo(candidate) <= mp)
            {
                best = value;
                shape = candidate;
            }
        }

        if (best <= 0)
            return null;

        var hunter = cell.Clone(true);
        hunter.Morphology = shape;
        return new Mutant(hunter, mp - cell.Morphology.MutationCostTo(shape));
    }
}
