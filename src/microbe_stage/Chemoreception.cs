using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   A short-range estimate of the steepest rise in the selected solute. All readings
///   are concentrations in micromolar, independent of transporter affinity and free storage.
/// </summary>
internal static class Chemoreception
{
    internal const float Range = 16;
    internal const double MinimumRelativeGain = 0.05;
    internal const double MinimumBackgroundGain = 0.01;
    internal const float Interval = 0.5f;

    private const float Step = 4;
    private const int Directions = 16;
    private static readonly Vector3[] Bearings = CreateBearings();

    /// <summary>
    ///   A cell has one inherited specificity. Non-default upgrade IDs are compound registry names.
    /// </summary>
    internal static Compound Target(IReadOnlyList<IReadOnlyPositionedOrganelle>? systems)
    {
        if (systems == null)
            return Compound.Invalid;

        for (int i = 0; i < systems.Count; ++i)
        {
            var system = systems[i];
            if (system.Definition.InternalName != "chemoreceptor")
                continue;

            if (system.Upgrades?.UnlockedFeatures is { } features)
            {
                for (int j = 0; j < features.Count; ++j)
                {
                    var id = features[j];
                    if (id != Constants.ORGANELLE_UPGRADE_SPECIAL_NONE &&
                        system.Definition.AvailableUpgrades.ContainsKey(id))
                    {
                        return SimulationParameters.Instance.GetCompound(id);
                    }
                }
            }

            return Compound.Phosphates;
        }

        return Compound.Invalid;
    }

    /// <summary>
    ///   Local water relative to undepleted background. With no diffuse stock, distinguish
    ///   a cloud from empty water without dividing by zero.
    /// </summary>
    internal static double LocalFraction(CompoundCloudSystem clouds, Vector3 position, Compound compound,
        out double baseline)
    {
        var probe = new Probe(clouds, compound);
        baseline = probe.Baseline;
        double local = probe.Read(position).Total;
        return baseline > 0 ? local / baseline : local > 0 ? 1 : 0;
    }

    internal static Signal? Sense(CompoundCloudSystem clouds, Vector3 position, Compound compound)
    {
        if (compound == Compound.Invalid)
            return null;

        var probe = new Probe(clouds, compound);
        var local = probe.Read(position);

        // Reject small fluctuations in abundant water and numerical traces in depleted water.
        double threshold = Math.Max(local.Total * MinimumRelativeGain,
            probe.Baseline > 0 ? probe.Baseline * MinimumBackgroundGain : probe.PerPixel);
        double bestSlope = 0;
        Signal? result = null;
        for (float distance = Step; distance <= Range; distance += Step)
        {
            foreach (var direction in Bearings)
            {
                var point = position + direction * distance;
                var sample = probe.Read(point);
                double gain = sample.Total - local.Total;
                if (gain < threshold || gain <= bestSlope * distance)
                    continue;

                bestSlope = gain / distance;
                result = new Signal(point, local, sample);
            }
        }

        return result;
    }

    private static Vector3[] CreateBearings()
    {
        var result = new Vector3[Directions];
        for (int i = 0; i < result.Length; ++i)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / Directions);
            result[i] = new Vector3(cos, 0, sin);
        }

        return result;
    }

    private readonly struct Probe
    {
        public readonly double PerPixel;
        public readonly double Baseline;

        private readonly CompoundCloudSystem clouds;
        private readonly Compound compound;
        private readonly int index;
        private readonly double perSample;

        public Probe(CompoundCloudSystem clouds, Compound compound)
        {
            this.clouds = clouds;
            this.compound = compound;
            var water = clouds.Sulfide;
            index = water.ChannelIndex(compound);
            double conversion = SimulationParameters.GetCompound(compound).Physical.ToAttomoles(1) / 1e6;
            if (compound is Compound.DissolvedOrganicMatter or Compound.ParticulateOrganicMatter)
            {
                var background = clouds.Organics.Background;
                perSample = conversion;
                PerPixel = conversion * DissolvedOrganics.ConcentrationPerDensity;
                Baseline = conversion * (compound == Compound.DissolvedOrganicMatter ?
                    background.Dissolved : background.Particulate);
            }
            else
            {
                perSample = conversion / SulfideSources.Volume;
                PerPixel = conversion * Constants.ABSORPTION_RATIO /
                    (clouds.Resolution * clouds.Resolution * MicrobeSpawner.MicrolitresPerArea);
                Baseline = index < 0 ? 0 : water.Channels[index].Background * perSample;
            }
        }

        public Reading Read(Vector3 point)
        {
            double background = compound is Compound.DissolvedOrganicMatter or Compound.ParticulateOrganicMatter ?
                clouds.Organics.BackgroundAt(point, compound) * perSample :
                index < 0 ? 0 : clouds.Sulfide.BackgroundAt(point, index) * perSample;
            return new Reading(background, clouds.AmountAvailable(compound, point, 1) * PerPixel);
        }
    }

    internal readonly record struct Reading(double Background, double Cloud)
    {
        public double Total => Background + Cloud;
    }

    internal readonly record struct Signal(Vector3 Position, Reading Here, Reading There);
}
