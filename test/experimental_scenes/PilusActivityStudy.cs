using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;
using Systems;

/// <summary>
///   Headless live-stage experiment. Run the companion scene with the seed, duration, replicates per
///   design and optional biome names after --. One row per tagged cell, no scripted AI inputs.
/// </summary>
public partial class PilusActivityStudy : Node
{
    private const int TicksPerSecond = 20;
    private const int LateStart = 10 * TicksPerSecond;
    private const float Step = 1.0f / TicksPerSecond;

    private static readonly string[] Designs =
    [
        "crawl", "flagellum", "filament", "hold", "idle", "weak", "strong", "active", "disabled",
        "idleMobile", "flagHold", "tough",
    ];

    private readonly Queue<BiomeType> remaining = new();
    private int seed;
    private int seconds;
    private int copies;

    public override void _Ready()
    {
        try
        {
            Configure(OS.GetCmdlineUserArgs());
        }
        catch (Exception e)
        {
            GD.PrintErr(e);
            GetTree().Quit(1);
        }
    }

    public override void _Process(double delta)
    {
        if (!remaining.TryDequeue(out var type))
        {
            GetTree().Quit();
            return;
        }

        try
        {
            Measure(type);
        }
        catch (Exception e)
        {
            GD.PrintErr(e);
            GetTree().Quit(1);
        }
    }

    private void Configure(string[] args)
    {
        seed = args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 101;
        seconds = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 30;
        copies = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 6;
        if (seconds <= 0 || copies <= 0)
            throw new ArgumentException("Duration and replicates must be positive");

        if (args.Length > 3)
        {
            foreach (var arg in args.Skip(3))
                remaining.Enqueue(Enum.Parse<BiomeType>(arg));
        }
        else
        {
            foreach (var type in Enum.GetValues<BiomeType>())
            {
                if (PilusAttachment.HasGround(type) || type is BiomeType.Epipelagic or BiomeType.IceShelf)
                    remaining.Enqueue(type);
            }
        }
    }

    private void Measure(BiomeType type)
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = seed });
        var world = game.GameWorld;
        var sites = world.Map.Patches.Values.Where(p => p.BiomeType == type).OrderBy(p => p.ID).ToArray();
        if (sites.Length == 0)
        {
            GD.Print("Missing site ", type, " for ", seed);
            return;
        }

        var random = new Random(seed * 100 + (int)type);
        var patch = sites[random.Next(sites.Length)];
        world.Map.CurrentPatch = patch;

        // Compare the same cohort in every habitat. Preserve chemistry, terrain, clouds and chunks.
        foreach (var resident in patch.SpeciesInPatch.Keys.ToList())
            patch.RemoveSpecies(resident);

        var environment = new DummyMicrobeSpawnEnvironment
        {
            CurrentBiome = patch.Biome,
            WorldSettings = world.WorldSettings,
        };

        var root = new Node3D();
        AddChild(root);
        var clouds = new CompoundCloudSystem();
        root.AddChild(clouds);
        var light = new DirectionalLight3D();
        root.AddChild(light);
        using var simulation = new MicrobeWorldSimulation();
        simulation.Init(root, clouds, environment);
        simulation.InitForCurrentGame(game);
        try
        {
            var manager = new PatchManager(simulation.SpawnSystem, simulation.MicrobeTerrainSystem,
                simulation.ProcessSystem, clouds, simulation.TimedLifeSystem, light) { CurrentGame = game };
            manager.ApplyChangedPatchSettingsIfNeeded(patch, environment);
            clouds.Organics.SetPatch(patch, world.PlayerSpecies.Generation);
            clouds.Sulfide.SetPatch(clouds, patch, world);
            var centre = new Vector3(random.Next(-300, 301), 0, random.Next(-300, 301));
            simulation.ReportPlayerPosition(centre);
            simulation.OverrideMicrobeAIRandomSeed(seed);

            // Let the environment initialise before starting the observation clock.
            for (int i = 0; i < TicksPerSecond; ++i)
                Advance();

            var samples = Spawn(simulation, world, environment, centre, random);
            var movement = new Dictionary<Entity, float>();
            for (int i = 0; i < seconds * TicksPerSecond; ++i)
            {
                Advance();
                movement.Clear();
                foreach (var anchor in simulation.AIAttachments.Active)
                    movement[anchor.Owner] = anchor.LastCrawlDistance;

                foreach (var sample in samples)
                    sample.Record(movement.GetValueOrDefault(sample.Cell), i);
            }

            string directory = ProjectSettings.GlobalizePath("res://reports/lab/pilus-calibration/");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, $"{seed}-{type}.csv");
            using var writer = new StreamWriter(path);
            writer.WriteLine("seed,patch,biome,design,id,ground,live,setup,attached,crawl,swim,distance,landings," +
                "attempts,lateAttached,lateCrawl,lateSwim");
            foreach (var sample in samples)
                sample.Write(writer, seed, patch);

            GD.Print("Measured ", path, " cells ", samples.Count);
        }
        finally
        {
            simulation.FreeNodeResources();
            root.Free();
        }

        void Advance()
        {
            if (!simulation.ProcessAll(Step))
                throw new InvalidOperationException("Expected one fixed update per sample");

            simulation.PhysicalWorld.WaitUntilPhysicsRunEnds();
            clouds._Process(Step);
        }
    }

    private List<Sample> Spawn(MicrobeWorldSimulation simulation, GameWorld world,
        IMicrobeSpawnEnvironment environment, Vector3 centre, Random random)
    {
        var designs = new Dictionary<Species, string>();
        var positions = new List<Vector3>();
        foreach (var design in Designs)
        {
            var species = world.NewMicrobeSpecies("Study", design);
            species.ApplyMutation(world.PlayerSpecies);
            var pili = species.Organelles.Single(o => o.Definition.HasPilusComponent);
            var sliders = pili.Definition.Sliders;
            var settings = pili.ModifiableUpgrades!;
            if (design == "disabled")
                settings.SetSlider(sliders[PilusStrength.AdhesionId], 0);

            if (design == "tough")
                settings.SetSlider(sliders[PilusStrength.AdhesionId], 5);

            settings.SetSlider(sliders[PilusStrength.LocomotionId], design switch
            {
                "hold" or "idle" or "flagHold" => 0,
                "weak" => 1,
                "strong" => 5,
                _ => 2,
            });

            if (design is "flagellum" or "flagHold")
            {
                var flagellum = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("flagellum"),
                    default, 0);
                if (!BacterialSystemLayout.FindSpace(species.Organelles, flagellum))
                    throw new InvalidOperationException("No space for a motor");

                species.Organelles.Add(flagellum);
            }

            if (design == "filament")
                species.Morphology = species.Morphology.ChangeForm(BacterialForm.Filament);

            if (design is "idle" or "active" or "idleMobile")
                species.ModifiableBehaviour.Activity = design == "active" ? Constants.MAX_SPECIES_ACTIVITY : 0;

            species.OnEdited();
            species.UpdateInitialCompounds();
            designs.Add(species, design);
            for (int i = 0; i < copies; ++i)
            {
                for (int attempt = 0; ; ++attempt)
                {
                    if (attempt >= 10000)
                        throw new InvalidOperationException("No space for study cohort");

                    var point = centre + new Vector3(random.Next(-60, 61), 0, random.Next(-60, 61));
                    if (simulation.MicrobeTerrainSystem.IsPositionBlocked(point, 2) ||
                        positions.Any(other => point.DistanceSquaredTo(other) < 36))
                    {
                        continue;
                    }

                    positions.Add(point);
                    var (recorder, _) = SpawnHelpers.SpawnMicrobeWithoutFinalizing(simulation, environment, species,
                        point, true, (null, 0), GameteType.All, out _, random: random);
                    SpawnHelpers.FinalizeEntitySpawn(recorder, simulation);
                    break;
                }
            }
        }

        simulation.ProcessDelaySpawnedEntitiesImmediately();
        var samples = new List<Sample>();
        simulation.EntitySystem.Query(new QueryDescription().WithAll<MicrobeAI, SpeciesMember>(),
            (Entity cell, ref SpeciesMember member) =>
            {
                if (designs.TryGetValue(member.Species, out var design))
                {
                    bool ground = PilusAttachment.TryGetBedDepth(world.Map.CurrentPatch!.BiomeType,
                        cell.Get<WorldPosition>().Position, out _);
                    samples.Add(new Sample(cell, design, ground));
                }
            });

        if (samples.Count != positions.Count)
            throw new InvalidOperationException($"Found {samples.Count} of {positions.Count} study cells");

        return samples;
    }

    private sealed class Sample(Entity entity, string design, bool ground)
    {
        private int live;
        private int setup;
        private int attached;
        private int crawl;
        private int swim;
        private float distance;
        private bool settled;
        private int landings;
        private int attempts;
        private int lateAttached;
        private int lateCrawl;
        private int lateSwim;
        private bool hadAnchor;

        public Entity Cell => entity;

        public void Record(float moved, int frame)
        {
            if (!entity.IsAliveAndHas<MicrobeAI>() || entity.Get<Health>().Dead)
                return;

            ++live;
            bool late = frame >= LateStart;
            ref var health = ref entity.Get<Health>();
            if (health.IsEncrusted)
            {
                ++attached;
                if (late)
                    ++lateAttached;

                if (!settled)
                    ++landings;

                if (moved > 0)
                {
                    ++crawl;
                    if (late)
                        ++lateCrawl;

                    distance += moved;
                }
            }
            else if (health.HasPilusAnchor)
            {
                ++setup;
                if (!hadAnchor)
                    ++attempts;
            }
            else if (entity.Get<MicrobeControl>().MovementDirection != Vector3.Zero)
            {
                ++swim;
                if (late)
                    ++lateSwim;
            }

            hadAnchor = health.HasPilusAnchor;
            settled = health.IsEncrusted;
        }

        public void Write(TextWriter writer, int worldSeed, Patch site)
        {
            writer.Write(FormattableString.Invariant($"{worldSeed},{site.ID},{site.BiomeType},{design},{entity.Id},"));
            writer.Write(FormattableString.Invariant($"{ground},{live},{setup},{attached},{crawl},{swim},"));
            writer.WriteLine(FormattableString.Invariant(
                $"{distance:F4},{landings},{attempts},{lateAttached},{lateCrawl},{lateSwim}"));
        }
    }
}
