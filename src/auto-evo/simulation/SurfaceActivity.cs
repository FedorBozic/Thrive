namespace AutoEvo;

/// <summary>
///   Expected use of a substrate across a patch. The population model has neither a position
///   on the bed nor a current ATP reserve, so average over landings, gaps and swimming bouts.
/// </summary>
internal readonly record struct SurfaceActivity(PilusStrength Pili, float Attached, float Crawling)
{
    // Collection pressures and the optional niche threshold use the original food search score.
    public const float ForagingSpeedScale = 6;

    // Raw swimming score per world unit/s in the sustained travel panel in doc/evolution_lab.md.
    public const float PredationSpeedScale = 0.016910714f;

    public float DamageFactor => 1 - Attached * PilusStrength.DamageReduction(Pili.Adhesion);

    public static SurfaceActivity Estimate(Species species, BiomeConditions biome)
    {
        if (species is not MicrobeSpecies cell || biome.PatchType is not { } type || !PilusAttachment.HasGround(type))
            return default;

        var strength = PilusStrength.Best(cell.Organelles.Organelles);
        if (strength.Adhesion == 0)
            return default;

        // Live AI study in doc/experimental/experiments/pilus_activity.md. Sessile cells usually
        // finish setup and stay put. Activity above the threshold leads to foraging even at the
        // founder's default activity. It is not a probability of being stationary.
        bool vents = type == BiomeType.Vents;
        if (cell.Behaviour.Activity < Constants.SESSILE_ACTIVITY_THRESHOLD)
            return new SurfaceActivity(strength, vents ? 0.70f : 0.92f, 0);

        // Active cells with adhesion alone kept moving. Flagellated and undulating cells
        // recovered ATP and left during setup. None of those stops earned protection.
        if (strength.Locomotion == 0 || HasSwimmingPropulsion(cell))
            return default;

        // Attachment is a fraction of living time. Crawling is a share of propulsion, so
        // excludes setup and stops. Faster crawlers reach obstacles and release more often.
        if (vents)
            return InterruptedCrawl(strength);

        float adjustment = (strength.Locomotion - 2) * 0.01f;
        return new SurfaceActivity(strength, 0.90f - adjustment, 0.98f - adjustment);
    }

    public static bool HasSwimmingPropulsion(MicrobeSpecies cell)
    {
        if (cell.Morphology.StrokeStrength > 0)
            return true;

        for (int i = 0; i < cell.Organelles.Count; ++i)
        {
            if (cell.Organelles[i].Definition.HasMovementComponent)
                return true;
        }

        return false;
    }

    // The vent estimate also approximates attachment during a chase between tidepool
    // banks (61% protected time for the level-two crawler in the paired trials).
    public static SurfaceActivity InterruptedCrawl(PilusStrength strength)
    {
        float adjustment = (strength.Locomotion - 2) * 0.03f;
        return new SurfaceActivity(strength, 0.60f - adjustment, 0.65f - adjustment);
    }

    public float Speed(float swimming, float speedScale = ForagingSpeedScale)
    {
        return swimming + Crawling * (PilusStrength.CrawlSpeed(Pili.Locomotion) * speedScale - swimming);
    }

    public void Apply(EnergyBalanceInfoSimple balance, MicrobeSpecies cell)
    {
        // Apply adult membership even in open water. ATP repair candidates use this same path.
        if (cell.ColonySize <= 1 && Attached <= 0 && Crawling <= 0)
            return;

        var upkeep = balance.Maintenance.WithActivity(cell.IsBacteria, cell.ColonySize, Pili.Adhesion, Attached);
        float change = upkeep.Total - balance.Maintenance.Total;
        balance.Maintenance = upkeep;
        balance.TotalConsumptionStationary += change;
        balance.FinalBalanceStationary -= change;
        balance.TotalConsumption += change;
        balance.FinalBalance -= change;
        if (Crawling <= 0 || balance.TotalMovement <= 0)
            return;

        // Replace propulsion during a crawl. Independent costs such as cilia still apply.
        float baseSwimming = balance.BaseMovement / (1 + cell.Morphology.StrokeCost);
        float crawl = baseSwimming * PilusStrength.CrawlCostFraction(Pili.Locomotion);
        float baseSaving = (balance.BaseMovement - crawl) * Crawling;
        float motorSaving = (balance.Flagella + balance.Actomyosin + balance.Axon) * Crawling;
        balance.BaseMovement -= baseSaving;
        balance.Flagella *= 1 - Crawling;
        balance.Actomyosin *= 1 - Crawling;
        balance.Axon *= 1 - Crawling;
        balance.TotalMovement -= baseSaving + motorSaving;
        balance.TotalConsumption -= baseSaving + motorSaving;
        balance.FinalBalance += baseSaving + motorSaving;
    }
}
