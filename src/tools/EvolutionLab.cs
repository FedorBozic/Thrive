using System;
using System.Globalization;
using System.IO;
using System.Linq;
using AutoEvo;
using Godot;
using Saving.Serializers;
using SharedBase.Archive;
using FileAccess = System.IO.FileAccess;

/// <summary>
///   Runs a single isolated world for the batch launcher. Only loaded by the lab scene.
/// </summary>
public partial class EvolutionLab : Node
{
    private GameWorld world = null!;
    private string directory = null!;
    private int generation;
    private string scenario = string.Empty;
    private string treatment = "combined";
    private string dynamics = "clade";
    private int target;
    private int interval;
    private bool inspectModifiers;
    private bool noHeat;
    private FileStream? lease;

    private string Checkpoint => Path.Combine(directory, "world.bin");

    public override void _Ready()
    {
        try
        {
            var arguments = OS.GetCmdlineUserArgs();
            directory = arguments[0];
            var seed = long.Parse(arguments[1], CultureInfo.InvariantCulture);
            target = int.Parse(arguments[2], CultureInfo.InvariantCulture);
            interval = int.Parse(arguments[3], CultureInfo.InvariantCulture);
            lease = File.Open(Path.Combine(directory, "worker.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);

            scenario = arguments[4];
            if (arguments.Length > 5)
                treatment = arguments[5];

            inspectModifiers = arguments.Contains("--modifiers");
            noHeat = arguments.Contains("--no-heat");
            bool noPhototrophy = arguments.Contains("--no-phototrophy");
            double hydrogen = 1;
            foreach (var argument in arguments.Skip(6))
            {
                if (argument.StartsWith("--dynamics=", StringComparison.Ordinal))
                {
                    dynamics = argument["--dynamics=".Length..];
                }
                else if (argument.StartsWith("--hydrogen=", StringComparison.Ordinal))
                {
                    hydrogen = double.Parse(argument["--hydrogen=".Length..], CultureInfo.InvariantCulture);
                }
            }

            if (!double.IsFinite(hydrogen) || hydrogen is < 0 or > 10)
                throw new ArgumentOutOfRangeException(nameof(hydrogen));

            // Each lab process owns one isolated world. Apply exclusions before constructing
            // any mutation strategies, including when resuming from a checkpoint.
            if (noHeat || noPhototrophy)
            {
                var light = SimulationParameters.GetCompound(Compound.Sunlight);
                var heat = SimulationParameters.GetCompound(Compound.Temperature);
                foreach (var system in SimulationParameters.Instance.GetAllOrganelles())
                {
                    if (system.RunnableProcesses.Any(p => (noHeat && p.Process.Inputs.ContainsKey(heat)) ||
                            (noPhototrophy && p.Process.Inputs.ContainsKey(light))))
                    {
                        system.AutoEvoCanPlace = false;
                        system.AutoEvoCanDevelop = false;
                        system.ExNovoDiscoveryChancePerMillionYears = 0;
                    }
                }
            }

            if (scenario == "Calibration")
            {
                EvolutionCalibration.Write(directory, seed, target);
                generation = target;
                WriteProgress();
                Finish(0);
                return;
            }

            if (File.Exists(Checkpoint))
            {
                world = LoadWorld(Checkpoint);
                generation = world.GenerationHistory.Keys.Max();
                if (world.WorldSettings.Seed != seed || !File.Exists(SnapshotPath()))
                    throw new InvalidDataException("World checkpoint does not match the experiment");
            }
            else
            {
                var settings = new WorldGenerationSettings
                {
                    Seed = seed,
                    PreferSunlitWater = IsSurfaceScenario(scenario),
                };
                switch (scenario)
                {
                    case "IronRich":
                        settings.IronLevel = WorldGenerationSettings.CompoundLevel.VeryHigh;
                        break;
                    case "SulfurRich":
                        settings.HydrogenSulfideLevel = WorldGenerationSettings.CompoundLevel.VeryHigh;
                        break;
                    case "SunlitNoIron":
                        settings.IronLevel = WorldGenerationSettings.CompoundLevel.None;
                        goto case "SunlitOrigin";
                    case "SunlitOrigin":
                    case string name when IsForagerScenario(name):
                    {
                        settings.Origin = WorldGenerationSettings.LifeOrigin.Panspermia;
                        break;
                    }

                    case "PondOrigin":
                        settings.Origin = WorldGenerationSettings.LifeOrigin.Pond;
                        break;
                    case "NoThermosynthesis":
                    case "NoPlume":
                    case "NoHydrolysis":
                    case "FadeNoHydrolysis":
                    case "NoUptake":
                    case "GlucoseFade":
                    case "FadeNoUptake":
                    case "FullSearch":
                    case "SulfurLate":
                    case "IronAdapted":
                    case "SulfurAdapted":
                    case "Default":
                    {
                        break;
                    }

                    default:
                        throw new ArgumentException("Unknown lab scenario");
                }

                world = GameProperties.StartNewMicrobeGame(settings).GameWorld;
                if (hydrogen != 1)
                {
                    foreach (var patch in world.Map.Patches.Values)
                    {
                        patch.CurrentSnapshot.HydrogenInput *= hydrogen;
                        HydrogenCycle.SetStock(patch, HydrogenCycle.Stock(patch) * hydrogen);
                    }
                }

                if (IsForagerScenario(scenario))
                    EvolutionCalibration.SeedForager(world, scenario);

                EvolutionTelemetry.Write(SnapshotPath(), world, 0, null, null);
                if (inspectModifiers)
                    EvolutionModifierTelemetry.Write(SnapshotPath(), world, 0);

                SaveProgress();
            }

            if (generation >= target)
                Finish(0);
        }
        catch (Exception e)
        {
            GD.PrintErr(e);
            Finish(1);
        }
    }

    public override void _Process(double delta)
    {
        try
        {
            EvolutionCalibration.TryAdaptation(world, generation, scenario);

            ++generation;
            var seed = WorldSeed.Derive(world.WorldSettings.Seed, WorldSeed.Domain.AutoEvoModifySpecies, generation);
            bool fade = scenario is "GlucoseFade" or "FadeNoUptake" or "FadeNoHydrolysis";
            if (fade && generation >= 5)
                FadeGlucose(world, generation);

            var run = Advance(world, seed, scenario == "FullSearch", scenario is "NoUptake" or "FadeNoUptake",
                scenario is "NoHydrolysis" or "FadeNoHydrolysis",
                noHeat || scenario == "NoThermosynthesis" || IsSurfaceScenario(scenario), scenario == "NoPlume", fade,
                treatment, dynamics);
            EvolutionTelemetry.Write(SnapshotPath(), world, generation, seed, run);
            if (inspectModifiers)
                EvolutionModifierTelemetry.Write(SnapshotPath(), world, generation);

            var pause = File.Exists(Path.Combine(directory, "..", "PAUSE"));
            if (generation % interval == 0 || generation == target || pause)
                SaveProgress();

            if (generation == target || pause)
                Finish(0);
        }
        catch (Exception e)
        {
            GD.PrintErr(e);
            Finish(1);
        }
    }

    // Remove a quarter of the G4 remainder per step, in addition to ordinary depletion.
    // Continue enforcing zero after G8 in case an event or diffusion adds a new cloud.
    internal static void FadeGlucose(GameWorld world, int generation)
    {
        float fraction = generation >= 8 ? 0 : (8 - generation) / (float)(9 - generation);
        foreach (var patch in world.Map.Patches.Values)
        {
            if (!patch.Biome.ChangeableCompounds.TryGetValue(Compound.Glucose, out var glucose))
                continue;

            glucose.Density *= fraction;
            patch.Biome.ModifyLongTermCondition(Compound.Glucose, glucose);
        }
    }

    internal static AutoEvoRun Advance(GameWorld world, long seed, bool exhaustivePreySearch = false,
        bool disableOrganicUptake = false, bool disableHydrolysis = false, bool disableThermosynthesis = false,
        bool disablePlumes = false, bool useLegacyGlucoseDecay = false, string treatment = "combined",
        string dynamics = "clade")
    {
        if (treatment is not ("reference" or "ammonia" or "founders" or "combined"))
            throw new ArgumentException("Unknown lab treatment", nameof(treatment));

        if (dynamics is not ("p2a" or "migration" or "settling" or "both" or "clade"))
            throw new ArgumentException("Unknown population dynamics", nameof(dynamics));

        // Serial steps keep each worker independent of task scheduling. Match the explorer's application order.
        var global = new AutoEvoGlobalCache(world.WorldSettings, treatment is "reference" or "founders")
        {
            DisableFounderReconsideration = treatment is "reference" or "ammonia",
            DisableOrganicUptake = disableOrganicUptake,
            DisableHydrolysis = disableHydrolysis,
            DisableThermosynthesis = disableThermosynthesis,
            UseMichePopulation = dynamics != "clade",
            FractionalMigration = dynamics is "migration" or "both" or "clade",
            EcologicalSettling = dynamics is "settling" or "both",
        };
        var run = new AutoEvoRun(world, global, seed)
        {
            ExhaustivePreySearch = exhaustivePreySearch,
            TrackMemoryInfo = true,
            Accounting = new PopulationAccounting(),
            DisablePlumes = disablePlumes,
        };

        while (!run.Finished)
            run.OneStep();

        if (!run.WasSuccessful)
            throw new InvalidOperationException("Auto-Evo aborted");

        var results = run.Results!;
        run.CalculateAndApplyFinalExternalEffectSizes();
        results.RegisterNewSpeciesForSummary(world);
        results.Accounting?.CaptureNutrients(world);
        results.StorePreviousPopulations(world.Map);
        results.ResourceUse.UseLegacyGlucoseDecay = useLegacyGlucoseDecay;
        world.OnTimePassed(1, results);
        run.ApplyAllResults(true);
        ++world.PlayerSpecies.Generation;
        world.GenerationHistory.Add(world.PlayerSpecies.Generation - 1,
            new GenerationRecord(world.TotalPassedTime, results.GetSpeciesRecords()));
        return run;
    }

    internal static GameWorld LoadWorld(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var data = new MemoryStream(bytes, 0, bytes.Length, false, true);
        var manager = new ThriveArchiveManager();
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        var restored = reader.ReadObjectOrNull<GameWorld>() ??
            throw new InvalidDataException("Missing world");
        manager.OnFinishRead(reader);
        return restored;
    }

    internal static void SaveWorld(GameWorld current, string path)
    {
        using var data = new MemoryStream();
        var manager = new ThriveArchiveManager();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.WriteObject(current);
        manager.OnFinishWrite(writer);
        using (var output = File.Create(path + ".tmp"))
            data.WriteTo(output);

        File.Move(path + ".tmp", path, true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            lease?.Dispose();

        base.Dispose(disposing);
    }

    private static bool IsSurfaceScenario(string name)
    {
        return name is "SunlitOrigin" or "SunlitNoIron" || IsForagerScenario(name);
    }

    private static bool IsForagerScenario(string name)
    {
        return name is "SunlitForager" or "SunlitPump" or "SunlitRedox";
    }

    private string SnapshotPath()
    {
        return Path.Combine(directory, $"{generation:D6}.json.gz");
    }

    private void SaveProgress()
    {
        SaveWorld(world, Checkpoint);
        WriteProgress();
    }

    private void WriteProgress()
    {
        var progress = Path.Combine(directory, "progress");
        File.WriteAllText(progress + ".tmp", generation.ToString(CultureInfo.InvariantCulture));
        File.Move(progress + ".tmp", progress, true);
        GD.Print("Saved lab generation ", generation);
    }

    private void Finish(int code)
    {
        SetProcess(false);
        lease?.Dispose();
        GetTree().Quit(code);
    }
}
