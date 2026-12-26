using System;
using System.Collections.Generic;
using System.Globalization;
using Arch.Core;
using Arch.Core.Extensions;
using AutoEvo;
using Components;
using Godot;

/// <summary>
///   Patch statistics for the cell under the inspection reticle.
/// </summary>
public partial class SpeciesSampleReport : Control
{
    private const int PageSize = 5;
    private const int RowHeight = 18;
    private const float Width = 338;

    private static readonly Color Ink = new("e1f3fa");
    private static readonly Color Secondary = new("b3cedb");
    private static readonly Color Mint = new("6ee5c4");
    private static readonly Color[] Palette =
    {
        new("ffc778"), new("86c9ff"), new("76e4bd"), new("d5abff"), new("ff9595"),
        new("dae879"), new("f6a6d1"), new("70dce7"),
    };

    private readonly List<(string Name, double Energy)> sources = new();
    private readonly List<string> patches = new();
    private Color accent;
    private Entity target = Entity.Null;
    private string name = string.Empty;
    private string status = string.Empty;
    private string density = string.Empty;
    private string energyTitle = string.Empty;
    private double cells;
    private double biomass;
    private double totalEnergy;
    private double refresh;
    private double elapsed;
    private int page;

#pragma warning disable CA2213 // Shared fonts
    private Font font = null!;
    private Font bold = null!;
    private Font figures = null!;
#pragma warning restore CA2213

    public override void _Ready()
    {
        font = GetThemeDefaultFont();
        bold = GD.Load<Font>("res://assets/fonts/Lato-Bold.ttf");
        figures = GD.Load<Font>("res://assets/fonts/variants/RobotoMono-Regular.tres");
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
            return;

        refresh -= delta;
        elapsed += delta;
        if (elapsed >= 3.5 && (patches.Count > PageSize || sources.Count > PageSize))
        {
            elapsed = 0;
            ++page;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var rule = accent with { A = 0.48f };
        DrawCircle(new Vector2(6, 12), 5, accent, false, 1.4f, true);
        DrawCircle(new Vector2(6, 12), 2, accent);
        DrawString(bold, new Vector2(19, 18), name, HorizontalAlignment.Left, Width - 110, 17, Ink);
        DrawString(figures, new Vector2(Width - 90, 17), status, HorizontalAlignment.Right, 90, 12, Secondary);
        DrawLine(new Vector2(0, 26), new Vector2(Width, 26), rule);
        DrawString(font, new Vector2(0, 44), Localization.Translate("SURVEY_DENSITY"),
            HorizontalAlignment.Left, Width - 155, 13, Secondary);
        DrawString(figures, new Vector2(Width - 155, 44), density, HorizontalAlignment.Right, 155, 14, Ink);

        Ring(0, Localization.Translate("SURVEY_CELLS"), cells, accent);
        Ring(1, Localization.Translate("SURVEY_BIOMASS"), biomass, Mint);
        Ring(2, Localization.Translate("SURVEY_ENERGY"), totalEnergy > 0 ? sources[0].Energy / totalEnergy : -1,
            Palette[0]);
        float y = 162;
        Section(energyTitle, y, sources.Count);
        y += RowHeight;
        if (sources.Count == 0)
        {
            DrawString(font, new Vector2(0, y), Localization.Translate("NO_DATA_TO_SHOW"),
                HorizontalAlignment.Left, Width, 13, Secondary);
            y += RowHeight;
        }

        int start = PageStart(sources.Count);
        for (int i = start; i < Math.Min(start + PageSize, sources.Count); ++i)
        {
            var source = sources[i];
            DrawCircle(new Vector2(5, y - 4), 3.5f, Palette[i % Palette.Length], true, -1, true);
            DrawString(font, new Vector2(16, y), source.Name, HorizontalAlignment.Left, Width - 80, 13, Ink);
            DrawString(figures, new Vector2(Width - 62, y), Percent(source.Energy / totalEnergy),
                HorizontalAlignment.Right, 62, 12, Ink);
            y += RowHeight;
        }

        y += 7;
        Section(Localization.Translate("SURVEY_RANGE").FormatSafe(patches.Count), y, patches.Count);
        y += RowHeight;
        start = PageStart(patches.Count);
        for (int i = start; i < Math.Min(start + PageSize, patches.Count); ++i)
        {
            if (i == 0 && cells > 0)
            {
                DrawCircle(new Vector2(5, y - 4), 3, accent, true, -1, true);
            }
            else
            {
                DrawCircle(new Vector2(5, y - 4), 3, accent, false, 1, true);
            }

            DrawString(font, new Vector2(16, y), patches[i], HorizontalAlignment.Left, Width - 16, 13, Ink);
            y += RowHeight;
        }
    }

    internal static double ReadEnergy(RunResults.SpeciesPatchEnergyResults? result,
        List<(string Name, double Energy)> sources)
    {
        sources.Clear();
        if (result == null)
            return 0;

        double total = 0;
        double hunting = 0;
        if (result.FoodEnergy.Count > 0)
        {
            // Use the compound's own name. The full niche description can clip the name off the end.
            foreach (var (source, amount) in result.FoodEnergy)
            {
                bool prey = source.Kind == RunResults.FoodKind.Prey;
                Add(prey ? null : source.GetDisplayName(), amount);
            }
        }
        else
        {
            // Older reports only stored the translated niche descriptions.
            foreach (var (description, niche) in result.PerNicheEnergy)
            {
                bool prey = description.TranslationKey == "PREDATION_FOOD_SOURCE";
                Add(prey ? null : description.ToString(), niche.CurrentSpeciesEnergy);
            }
        }

        if (hunting > 0)
            sources.Add((Localization.Translate("SURVEY_HUNTING"), hunting));

        sources.Sort(static (a, b) => b.Energy.CompareTo(a.Energy));
        return total;

        void Add(string? label, double amount)
        {
            if (amount <= 0 || !double.IsFinite(amount))
                return;

            total += amount;
            if (label == null)
            {
                hunting += amount;
            }
            else
            {
                sources.Add((label, amount));
            }
        }
    }

    internal void Inspect(GameWorld world, Entity entity, SpeciesSurvey survey)
    {
        bool changed = !Visible || target != entity;
        if (changed)
        {
            page = 0;
            elapsed = 0;
            target = entity;
        }

        string healthText = entity.Has<PlayerMarker>() ? Localization.Translate("PLAYER") :
            entity.TryGet<Health>(out var health) ? $"♥ {health.CurrentHealth:0.#} / {health.MaxHealth:0.#}" :
            string.Empty;
        if (status != healthText)
        {
            status = healthText;
            QueueRedraw();
        }

        if (!changed && refresh > 0)
            return;

        refresh = 0.5;
        var species = entity.Get<SpeciesMember>().Species;
        var patch = world.Map.CurrentPatch!;
        name = species.GetDisplayName();
        accent = Color.FromString(Settings.Instance.InterfaceAccent.Value, Colors.SkyBlue);
        double allCells = 0;
        double allMass = 0;
        double ownCells = 0;
        double ownMass = 0;
        foreach (var resident in patch.SpeciesInPatch.Keys)
        {
            double count = Density(patch, resident);
            if (count <= 0)
                continue;

            // Bacterial colonies already count members. Multicellular population counts organisms.
            double cellCount = resident is MulticellularSpecies multi ?
                count * multi.ModifiableGameplayCells.Count : count;
            double mass = count * (resident is MicrobeSpecies microbe ?
                microbe.BiomassPerCell : resident.GetPredationTargetSizeFactor());
            allCells += cellCount;
            allMass += mass;
            if (resident == species)
            {
                ownCells = cellCount;
                ownMass = mass;
            }
        }

        density = MicrobePopulation.Density(ownCells).ToString();
        cells = allCells > 0 ? ownCells / allCells : -1;
        biomass = allMass > 0 ? ownMass / allMass : -1;
        patches.Clear();
        if (ownCells > 0)
            patches.Add(patch.Name.ToString());

        foreach (var other in world.Map.Patches.Values)
        {
            if (patch != other && Density(other, species) > 0)
                patches.Add(other.Name.ToString());
        }

        totalEnergy = ReadEnergy(survey.GetEnergy(world, species), sources);
        energyTitle = survey.Estimated ? Localization.Translate("SURVEY_ENERGY_ESTIMATE") :
            Localization.Translate("SURVEY_ENERGY_LAST");
        CustomMinimumSize = new Vector2(Width, 192 + RowHeight *
            (Math.Clamp(sources.Count, 1, PageSize) + Math.Clamp(patches.Count, 1, PageSize)));
        Show();
        QueueRedraw();
    }

    private static double Density(Patch patch, Species species)
    {
        return patch.GetSpeciesGameplayPopulation(species);
    }

    private static string Percent(double fraction)
    {
        if (fraction < 0)
            return "—";
        if (fraction is > 0 and < 0.001)
            return "<" + 0.1.ToString(CultureInfo.CurrentCulture) + "%";
        if (fraction is > 0.999 and < 1)
            return ">" + 99.9.ToString(CultureInfo.CurrentCulture) + "%";

        return (fraction * 100).ToString("0.#", CultureInfo.CurrentCulture) + "%";
    }

    private int PageStart(int count)
    {
        return count <= PageSize ? 0 : page % ((count + PageSize - 1) / PageSize) * PageSize;
    }

    private void Section(string title, float y, int count)
    {
        DrawLine(new Vector2(0, y - 16), new Vector2(Width, y - 16), accent with { A = 0.4f });
        DrawString(bold, new Vector2(0, y), title, HorizontalAlignment.Left, Width - 52, 13, accent.Lerp(Ink, 0.32f));
        if (count > PageSize)
        {
            string position = $"{PageStart(count) / PageSize + 1} / {(count + PageSize - 1) / PageSize}";
            DrawString(figures, new Vector2(Width - 52, y), position, HorizontalAlignment.Right, 52, 11, Secondary);
        }
    }

    private void Ring(int index, string label, double value, Color colour)
    {
        float slot = Width / 3;
        var centre = new Vector2((index + 0.5f) * slot, 89);
        DrawArc(centre, 29, 0, MathF.Tau, 80, new Color("071c2a"), 6, true);
        for (int i = 0; i < 40; ++i)
        {
            var v = Vector2.FromAngle(i * MathF.Tau / 40);
            DrawLine(centre + v * 34, centre + v * (i % 10 == 0 ? 38 : 35),
                Secondary with { A = i % 10 == 0 ? 0.9f : 0.42f }, 1, true);
        }

        float angle = -MathF.PI / 2;
        if (index == 2)
        {
            for (int i = 0; i < sources.Count; ++i)
                Segment(sources[i].Energy / totalEnergy, Palette[i % Palette.Length], sources.Count > 1);
        }
        else if (value > 0)
        {
            Segment(value, colour, false);
        }

        DrawString(figures, centre + new Vector2(-27, 4), Percent(value), HorizontalAlignment.Center, 54, 12,
            index == 2 ? colour : Ink);
        DrawString(bold, new Vector2(index * slot, 140), label, HorizontalAlignment.Center, slot, 13, Secondary);

        void Segment(double share, Color tint, bool gap)
        {
            float end = angle + (float)share * MathF.Tau;
            float stop = gap ? end - MathF.Min(0.055f, (end - angle) / 4) : end;
            if (Settings.Instance.GUILightEffectsEnabled)
                DrawArc(centre, 29, angle, stop, 80, tint with { A = 0.16f }, 9, true);

            DrawArc(centre, 29, angle, stop, 80, tint, 4.5f, true);
            angle = end;
        }
    }
}

/// <summary>
///   Keep only the energy breakdowns for the stage. Never read a running Auto-Evo worker's results.
/// </summary>
internal sealed class SpeciesSurvey
{
    private readonly Dictionary<Species, RunResults.SpeciesPatchEnergyResults> energy = new();
    private Patch? surveyed;
    private double time;

    public bool Estimated { get; private set; }

    public void Capture(GameWorld world, RunResults? results)
    {
        energy.Clear();
        surveyed = results == null ? null : world.Map.CurrentPatch;
        time = world.TotalPassedTime;
        Estimated = false;
        if (surveyed == null || results == null)
            return;

        foreach (var species in surveyed.SpeciesInPatch.Keys)
        {
            if (results.SpeciesHasResults(species) &&
                results.GetPatchEnergyResults(species).TryGetValue(surveyed, out var breakdown))
            {
                energy[species] = breakdown;
            }
        }
    }

    public RunResults.SpeciesPatchEnergyResults? GetEnergy(GameWorld world, Species species)
    {
        var patch = world.Map.CurrentPatch!;
        if (surveyed != patch || time != world.TotalPassedTime)
        {
            // A new or reloaded stage has no editor report. Run one isolated patch prediction and
            // discard its population changes. Reuse the resulting breakdown for every subsequent hover.
            var settings = world.WorldSettings;
            var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings)
            {
                CollectEnergyInformation = true,
                PatchesToRun = { patch },
                CladeWorld = CladeRules.For(world) == null ? null : world,
            };
            var cache = new SimulationCache(settings);
            if (config.CladeWorld == null)
                new GenerateMiche(patch, cache, new AutoEvoGlobalCache(settings)).RunStep(config.Results);

            MichePopulation.Simulate(config, cache, new Random(0));
            Capture(world, config.Results);
            Estimated = true;
        }

        return energy.GetValueOrDefault(species);
    }
}
